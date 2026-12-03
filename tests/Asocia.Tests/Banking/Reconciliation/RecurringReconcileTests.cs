using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Reconciliation;

// Revisar ingresos con cuota mensual: mes propuesto, elección de otro mes,
// socio sin cuota, deshacer, masiva y campo de puntuación.
public sealed class RecurringReconcileTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Confirmar con el mes por defecto: paga el mes del ingreso y la tira
    // dice el mes («febrero 2027»).
    [Fact]
    public async Task ConfirmPost_DefaultMonth_PaysSuggested()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        await EnsureMonthlyChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("learnAlias", "true"),
            });
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Deshacer", html, StringComparison.Ordinal);
        Assert.Contains("Marta Puig Soler", html, StringComparison.Ordinal);
        Assert.Contains("febrero 2027", html, StringComparison.Ordinal);

        Assert.Equal(FeeChargeStatus.Paid, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(FeeChargeStatus.Pending, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));
    }

    // Confirmar eligiendo otro mes: paga ese mes.
    [Fact]
    public async Task ConfirmPost_ChosenMonth_PaysChosen()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        await EnsureMonthlyChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("chosenMonth", "2027-01-01"),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("enero 2027", html, StringComparison.Ordinal);
        Assert.Equal(FeeChargeStatus.Paid, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));
        Assert.Equal(FeeChargeStatus.Pending, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
    }

    // Un ingreso de 300 € con cuota de 150 € cubre dos meses y empieza por
    // el atraso más antiguo (diciembre), que es lo que propone el mes.
    [Fact]
    public async Task ConfirmPost_DoubleAmount_CoversTwoMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        await EnsureMonthlyChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 300,
            booking: new DateOnly(2027, 3, 20));

        var page = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}");
        Assert.Contains("Cubre diciembre 2026, enero 2027", page, StringComparison.Ordinal);

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        Assert.Equal(0, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2026, 12, 1)));
        Assert.Equal(0, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));
        Assert.Equal(150, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
    }

    // Un socio de 200 € que debe febrero a mayo y transfiere 800 € el 3 de
    // junio para ponerse al día: se propone febrero y, al confirmar sin
    // cambiar nada, se saldan febrero a mayo y junio sigue pendiente.
    [Fact]
    public async Task ConfirmPost_ArrearsCovered_StartsAtOldestPending()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.Time.SetUtcNow(new DateTimeOffset(2027, 6, 3, 12, 0, 0, TimeSpan.Zero));
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2027, 1, 1), amount: 200);
        var accountId = await SeedAccountAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 6, 3));
            var januaryId = await ChargeIdAsync(factory.Services, martaId, new DateOnly(2027, 1, 1));
            await charges.RecordPaymentAsync(januaryId, 200, new DateOnly(2027, 1, 10), PaymentMethod.Cash);
        }

        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 800,
            booking: new DateOnly(2027, 6, 3));

        var page = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}");
        Assert.Contains(
            "Cubre febrero, marzo, abril y mayo 2027", page, StringComparison.Ordinal);

        // Tal como llega el formulario: el desplegable «Mes» envía el mes
        // que sale seleccionado, que es febrero.
        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("chosenMonth", "2027-02-01"),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        Assert.Equal(0, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
        Assert.Equal(0, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 3, 1)));
        Assert.Equal(0, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 4, 1)));
        Assert.Equal(0, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 5, 1)));
        Assert.Equal(200, await PendingAmountAsync(factory.Services, martaId, new DateOnly(2027, 6, 1)));
    }

    // «Otro socio» con mes: al elegir a Laia se propone su mes y se confirma.
    [Fact]
    public async Task ConfirmPost_OtherMember_WithMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        _ = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var laiaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 6, joinedOn: new DateOnly(2026, 12, 1), amount: 150,
            firstName: "Laia", lastName: "Font Casals", email: "laia@example.org");
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        var search = await MembersTestHelper.GetStringAsync(
            client, treasurerId,
            $"/Banking/Reconcile?handler=SearchMembers&assign={transactionId}&accountId={accountId}&q=Laia");
        Assert.Contains("Laia Font Casals", search, StringComparison.Ordinal);
        Assert.Contains("Mes", search, StringComparison.Ordinal);

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", laiaId.ToString()),
                new("chosenMonth", "2027-04-01"),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Laia Font Casals", html, StringComparison.Ordinal);
        Assert.Contains("abril 2027", html, StringComparison.Ordinal);
        Assert.Equal(FeeChargeStatus.Paid, await ChargeStatusAsync(factory.Services, laiaId, new DateOnly(2027, 4, 1)));
    }

    // Socio sin cuota mensual: mensaje nuevo con enlace a su edición, y el
    // error antiguo («Hay que indicar al menos una deuda») ya no sale.
    [Fact]
    public async Task ConfirmPost_MemberWithoutFee_ShowsMessage()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 5);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", memberId.ToString()),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Este socio no tiene cuota mensual asignada", html, StringComparison.Ordinal);
        Assert.Contains("Editar socio", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Hay que indicar al menos una deuda", html, StringComparison.Ordinal);
    }

    // Socio sin cuota pero con un cargo puntual: se puede asignar a mano.
    [Fact]
    public async Task ConfirmPost_MemberWithoutFee_WithSingleCharge_Confirms()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateSingleChargeAsync(factory.Services, memberId, feeTypeId, 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 60,
            booking: new DateOnly(2027, 2, 20));

        var response = await ChargesTestHelper.PostFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new Dictionary<string, string?>
            {
                ["transactionId"] = transactionId.ToString(),
                ["accountId"] = accountId.ToString(),
                ["memberId"] = memberId.ToString(),
                ["chargeIds"] = chargeId.ToString(),
                ["learnAlias"] = "false",
            });

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                BankTransactionStatus.Matched,
                (await db.BankTransactions.SingleAsync(t => t.Id == transactionId)).Status);
        }
    }

    // Deshacer deja el mes pendiente.
    [Fact]
    public async Task Undo_AfterConfirm_LeavesMonthPending()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        List<KeyValuePair<string, string?>> ConfirmFields() => new()
        {
            new("transactionId", transactionId.ToString()),
            new("accountId", accountId.ToString()),
            new("memberId", martaId.ToString()),
            new("learnAlias", "false"),
        };

        var confirmed = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", ConfirmFields());
        confirmed.EnsureSuccessStatusCode();
        Assert.Equal(FeeChargeStatus.Paid, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));

        var undone = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Undo",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
            });
        undone.EnsureSuccessStatusCode();

        Assert.Equal(FeeChargeStatus.Pending, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 2, 1)));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync());
        }
    }

    // La masiva usa el mes de SuggestMonth: el ingreso de abril paga abril
    // aunque haya meses anteriores pendientes.
    [Fact]
    public async Task ConfirmAll_UsesSuggestedMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await SeedAccountAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            var marchId = await ChargeIdAsync(factory.Services, martaId, new DateOnly(2027, 3, 1));
            await charges.RecordPaymentAsync(marchId, 150, new DateOnly(2027, 3, 5), PaymentMethod.Cash);
        }

        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 4, 3));
        _ = transactionId;

        ReconciliationBulkResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            result = await service.ConfirmAllAsync(accountId, minScore: 0.9, treasurerId);
        }

        Assert.Equal(1, result.Confirmed);
        Assert.Equal(FeeChargeStatus.Paid, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 4, 1)));
        Assert.Equal(FeeChargeStatus.Pending, await ChargeStatusAsync(factory.Services, martaId, new DateOnly(2027, 1, 1)));
    }

    // El campo «Puntuación mínima» ya no aparece, y el botón masivo tiene el
    // nombre nuevo.
    [Fact]
    public async Task ReconcilePage_HidesMinScoreField()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        _ = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await SeedAccountAsync(factory.Services);
        _ = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        var html = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}");

        Assert.DoesNotContain("Puntuación mínima", html, StringComparison.Ordinal);
        Assert.Contains("Confirmar todos los muy probables (1)", html, StringComparison.Ordinal);
    }

    // «Quién debe qué» no muestra el mes por adelantado que aún no ha vencido.
    [Fact]
    public async Task ChargesIndex_ExcludesAdvanceMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        _ = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Fees/Charges/Index");

        Assert.Contains("Marzo 2027", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Abril 2027", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Mayo 2027", html, StringComparison.Ordinal);
    }

    // Asignación masiva de cuota desde el tipo: pide confirmación con el
    // número de socios y genera sus meses.
    [Fact]
    public async Task AssignMonthly_FromType_AssignsAndGenerates()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        _ = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci5@example.org", number: 5, joinedOn: new DateOnly(2027, 1, 10));
        _ = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci6@example.org", number: 6, joinedOn: new DateOnly(2027, 2, 10));
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, amount: 150);

        var index = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Fees/Types");
        Assert.Contains("Asignar a los socios activos sin cuota", index, StringComparison.Ordinal);

        var response = await ChargesTestHelper.PostFormAsync(
            client, treasurerId, $"/Fees/Types?handler=Assign&id={feeTypeId}",
            new Dictionary<string, string?> { ["id"] = feeTypeId.ToString() });
        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(3, await db.Members.CountAsync(m => m.RecurringFeeTypeId == feeTypeId));
            Assert.Equal(14, await db.FeeCharges.CountAsync(c => c.FeeTypeId == feeTypeId));
        }

        var after = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Fees/Types");
        Assert.Contains("Se ha asignado la cuota a 3 socios", after, StringComparison.Ordinal);
    }

    // Un mes posterior a la baja se rechaza también desde Revisar ingresos,
    // con el texto traducido, y no crea la cuota.
    [Fact]
    public async Task ConfirmPost_MonthAfterLeave_ShowsTranslatedError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 150,
            booking: new DateOnly(2027, 2, 20));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(martaId))!;
            member.LeftOn = new DateOnly(2027, 3, 15);
            member.LeaveReason = LeaveReason.Voluntary;
            await db.SaveChangesAsync();
        }

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("chosenMonth", "2027-04-01"),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("periodo de alta", html, StringComparison.Ordinal);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(
                c => c.MemberId == martaId && c.PeriodStart == new DateOnly(2027, 4, 1)));
        }
    }

    // Si la confirmación falla después de haber creado el mes elegido, el
    // mes no se queda: revisar ingresos no genera cuotas a medias.
    [Fact]
    public async Task ConfirmPost_FailsAfterCreatingMonth_LeavesNoCharge()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaId = await SeedMonthlyMemberAsync(
            factory.Services, number: 5, joinedOn: new DateOnly(2026, 12, 1), amount: 150);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 5000,
            booking: new DateOnly(2027, 2, 20));
        var chosen = new DateOnly(2027, 8, 1);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(
                c => c.MemberId == martaId && c.PeriodStart == chosen));
        }

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("chosenMonth", "2027-08-01"),
                new("learnAlias", "false"),
            });
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("sobran", html, StringComparison.OrdinalIgnoreCase);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.FeeCharges.AnyAsync(
                c => c.MemberId == martaId && c.PeriodStart == chosen));
            Assert.Equal(
                BankTransactionStatus.Unreviewed,
                (await db.BankTransactions.SingleAsync(t => t.Id == transactionId)).Status);
        }
    }

    private static async Task<int> SeedMonthlyTypeAsync(IServiceProvider services, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 5;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<int> SeedMonthlyMemberAsync(
        IServiceProvider services, int number, DateOnly joinedOn, decimal amount,
        string firstName = "Marta", string lastName = "Puig Soler", string? email = null,
        decimal? customAmount = null)
    {
        var feeTypeId = await SeedMonthlyTypeAsync(services, amount);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: email ?? $"soci{number}@example.org", number: number,
            firstName: firstName, lastName: lastName, joinedOn: joinedOn);
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeTypeId;
        member.RecurringFeeAmount = customAmount;
        await db.SaveChangesAsync();
        return memberId;
    }

    // Los GET ya no generan cuotas: en produccion las crea el servicio diario
    // (o el POST ensure-due de React). Los tests de la pagina lo simulan.
    private static async Task EnsureMonthlyChargesAsync(
        IServiceProvider services, DateOnly today)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IRecurringFeeService>()
            .EnsureChargesAsync(today);
    }

    private static async Task<int> CreateSingleChargeAsync(        IServiceProvider services, int memberId, int feeTypeId, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        var charge = await service.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), "Cuota de ingreso");
        return charge.Id;
    }

    private static async Task<FeeChargeStatus> ChargeStatusAsync(
        IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.MemberId == memberId && c.PeriodStart == periodStart);
        return FeeChargeStatusCalculator.Compute(charge, charge.Payments, new DateOnly(2027, 4, 1)).Status;
    }

    private static async Task<int> ChargeIdAsync(IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges
            .Where(c => c.MemberId == memberId && c.PeriodStart == periodStart)
            .Select(c => c.Id)
            .SingleAsync();
    }

    // Lo que queda por pagar de un mes, sin depender de la fecha de hoy.
    private static async Task<decimal> PendingAmountAsync(
        IServiceProvider services, int memberId, DateOnly periodStart)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.MemberId == memberId && c.PeriodStart == periodStart);
        return charge.Amount - charge.Payments.Sum(p => p.Amount);
    }

    private static async Task<int> SeedAccountAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var existing = await db.BankAccounts.Select(a => a.Id).FirstOrDefaultAsync();
        if (existing != 0)
        {
            return existing;
        }

        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    private static async Task<int> SeedTransactionAsync(
        IServiceProvider services, int accountId, string movement, string details, decimal amount, DateOnly booking)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importId = await db.BankStatementImports
            .Where(i => i.BankAccountId == accountId)
            .Select(i => i.Id)
            .FirstOrDefaultAsync();
        if (importId == 0)
        {
            var import = new BankStatementImport
            {
                BankAccountId = accountId,
                OriginalFileName = "moviments.xls",
                FileSha256 = Guid.NewGuid().ToString("N"),
                ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
            };
            db.BankStatementImports.Add(import);
            await db.SaveChangesAsync();
            importId = import.Id;
        }

        var transaction = new BankTransaction
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = booking,
            ValueDate = booking,
            Movement = movement,
            Details = details,
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }
}
