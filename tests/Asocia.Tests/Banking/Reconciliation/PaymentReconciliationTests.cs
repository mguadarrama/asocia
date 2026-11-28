using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Reconciliation;

// Servicio y página de conciliación. Criterios 7, 8 y 11 de la tarea 032,
// más la atomicidad que exige el encargo del orquestador.
public sealed class PaymentReconciliationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Criterio 8: al confirmar se crean los pagos con BankTransactionId, la
    // deuda pasa a pagada y el movimiento a Matched; Deshacer lo revierte.
    [Fact]
    public async Task Confirm_CreatesPayments_MarksMatched_AndUndoRestores()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, chargeId, transactionId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.ConfirmAsync(transactionId, martaId, [chargeId], learnAlias: false, treasurerId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var payment = await db.FeePayments.SingleAsync();
            Assert.Equal(chargeId, payment.FeeChargeId);
            Assert.Equal(60, payment.Amount);
            Assert.Equal(transactionId, payment.BankTransactionId);
            Assert.Equal(treasurerId, payment.RecordedByMemberId);
            Assert.Equal(PaymentMethod.BankTransfer, payment.Method);

            var state = await ChargeStateAsync(factory.Services, chargeId);
            Assert.Equal(FeeChargeStatus.Paid, state.Status);

            var transaction = await db.BankTransactions.SingleAsync(t => t.Id == transactionId);
            Assert.Equal(BankTransactionStatus.Matched, transaction.Status);
            Assert.Equal(treasurerId, transaction.ReviewedByMemberId);
            Assert.NotNull(transaction.ReviewedAtUtc);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.UndoAsync(transactionId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync());
            var transaction = await db.BankTransactions.SingleAsync(t => t.Id == transactionId);
            Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
            Assert.Null(transaction.ReviewedByMemberId);
            Assert.Null(transaction.ReviewedAtUtc);

            var state = await ChargeStateAsync(factory.Services, chargeId);
            Assert.Equal(FeeChargeStatus.Pending, state.Status);
            Assert.Equal(60, state.PendingAmount);
        }
    }

    // Criterio 7: tras confirmar "JOAN VILA ROCA" como Jordi con learnAlias,
    // el siguiente movimiento igual propone a Jordi con AliasMatch.
    [Fact]
    public async Task Confirm_LearnsAlias_NextMovementMatchesByAlias()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var jordiId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "jordi@example.org", number: 9,
            firstName: "Jordi", lastName: "Vila Closa");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var firstCharge = await CreateChargeAsync(factory.Services, jordiId, feeTypeId, amount: 60);
        var secondCharge = await CreateChargeAsync(factory.Services, jordiId, feeTypeId, amount: 60);
        _ = secondCharge;
        var accountId = await SeedAccountAsync(factory.Services);
        var firstId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "JOAN VILA ROCA", 60);
        var secondId = await SeedTransactionAsync(
            factory.Services, accountId, "JOAN VILA ROCA", "QUOTA 2027", 60);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.ConfirmAsync(firstId, jordiId, [firstCharge], learnAlias: true, treasurerId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var alias = await db.MemberPayerAliases.SingleOrDefaultAsync(a => a.MemberId == jordiId);
            Assert.NotNull(alias);
            Assert.Equal("joan vila roca", alias.Text);

            var matcher = scope.ServiceProvider.GetRequiredService<IPaymentMatcher>();
            var today = new DateOnly(2027, 4, 1);
            var candidates = await ReconciliationCandidates.LoadAsync(db, today);
            var second = await db.BankTransactions.SingleAsync(t => t.Id == secondId);
            var best = matcher.Suggest(second, candidates).FirstOrDefault();
            Assert.NotNull(best);
            Assert.Equal(jordiId, best.MemberId);
            Assert.Contains(MatchReason.AliasMatch, best.Reasons);
        }
    }

    // Atomicidad: si la segunda deuda está anulada, no queda ningún pago de
    // la primera y el movimiento sigue sin revisar.
    [Fact]
    public async Task Confirm_SecondChargeCancelled_RollsBackEverything()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var firstId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        var secondId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.CancelAsync(secondId, "Duplicada");
        }

        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF", "MARTA PUIG SOLER", 120);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
                service.ConfirmAsync(transactionId, memberId, [firstId, secondId], learnAlias: false, treasurerId));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync());
            var transaction = await db.BankTransactions.SingleAsync(t => t.Id == transactionId);
            Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
        }
    }

    [Fact]
    public async Task Confirm_AlreadyReviewedOrExpense_Throws()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, chargeId, transactionId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var accountId = await SingleAccountIdAsync(factory.Services);
        var expenseId = await SeedTransactionAsync(
            factory.Services, accountId, "REBUT", "FACTURA AIGUA", -45.20m);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.ConfirmAsync(transactionId, martaId, [chargeId], learnAlias: false, treasurerId);
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
                service.ConfirmAsync(transactionId, martaId, [chargeId], learnAlias: false, treasurerId));
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
                service.ConfirmAsync(expenseId, martaId, [chargeId], learnAlias: false, treasurerId));
        }
    }

    [Fact]
    public async Task Confirm_Overpayment_ThrowsFeeOverpayment()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 100);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            var ex = await Assert.ThrowsAsync<FeeOverpaymentException>(() =>
                service.ConfirmAsync(transactionId, memberId, [chargeId], learnAlias: false, treasurerId));
            Assert.Equal(100, ex.Attempted);
            Assert.Equal(60, ex.Pending);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync());
        }
    }

    // Revisión punto 1: dos ingresos de 60 € con una sola deuda de 60 €.
    // El lote confirma el primero y salta el segundo (queda Unreviewed);
    // no se deshace todo.
    [Fact]
    public async Task ConfirmAll_TwoIncomesOneDebt_ConfirmsFirstSkipsSecond()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, chargeId, firstTx) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        _ = (martaId, chargeId);
        var accountId = await SingleAccountIdAsync(factory.Services);
        var secondTx = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSFER IMMEDIATA", "MARTA PUIG SOLER", 60);

        ReconciliationBulkResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            result = await service.ConfirmAllAsync(accountId, minScore: 0.9, treasurerId);
        }

        Assert.Equal(1, result.Confirmed);
        Assert.Equal(1, result.Skipped);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                BankTransactionStatus.Matched,
                (await db.BankTransactions.SingleAsync(t => t.Id == firstTx)).Status);
            Assert.Equal(
                BankTransactionStatus.Unreviewed,
                (await db.BankTransactions.SingleAsync(t => t.Id == secondTx)).Status);
            Assert.Equal(1, await db.FeePayments.CountAsync());
        }
    }

    // Revisión punto 2: 65 € sobre una deuda de 60 € falla sin la casilla y
    // con ella deja la deuda pagada con 65 € en un solo pago.
    [Fact]
    public async Task Confirm_Overpayment_FailsUnlessAllowed()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 65);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await Assert.ThrowsAsync<FeeOverpaymentException>(() =>
                service.ConfirmAsync(transactionId, memberId, [chargeId], learnAlias: false, treasurerId));
            Assert.Equal(0, await CountPaymentsAsync(scope.ServiceProvider));
            await service.ConfirmAsync(
                transactionId, memberId, [chargeId], learnAlias: false, treasurerId, allowOverpayment: true);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var payment = await db.FeePayments.SingleAsync();
            Assert.Equal(65, payment.Amount);
            Assert.Equal(transactionId, payment.BankTransactionId);
            var state = await ChargeStateAsync(factory.Services, chargeId);
            Assert.Equal(FeeChargeStatus.Paid, state.Status);
        }
    }

    [Fact]
    public async Task ConfirmAll_ConfirmsOnlyAboveThreshold()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (_, _, martaTx) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var otherId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "quim@example.org", number: 7,
            firstName: "Quim", lastName: "Roig Valls");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var otherCharge = await CreateChargeAsync(factory.Services, otherId, feeTypeId, amount: 60);
        _ = otherCharge;
        var accountId = await SingleAccountIdAsync(factory.Services);
        var numberTx = await SeedTransactionAsync(
            factory.Services, accountId, "TRASPAS", "QUOTA 2027 SOCI 7", 60);
        var anonymousTx = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSFER", "DONATIU ANONIM", 25);

        int confirmed;
        int skipped;
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            var result = await service.ConfirmAllAsync(accountId, minScore: 0.9, treasurerId);
            confirmed = result.Confirmed;
            skipped = result.Skipped;
        }

        Assert.Equal(1, confirmed);
        Assert.Equal(2, skipped);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                BankTransactionStatus.Matched,
                (await db.BankTransactions.SingleAsync(t => t.Id == martaTx)).Status);
            Assert.Equal(
                BankTransactionStatus.Unreviewed,
                (await db.BankTransactions.SingleAsync(t => t.Id == numberTx)).Status);
            Assert.Equal(
                BankTransactionStatus.Unreviewed,
                (await db.BankTransactions.SingleAsync(t => t.Id == anonymousTx)).Status);
        }
    }

    [Fact]
    public async Task MarkNotAFee_Ignore_AndUndo_ReturnToUnreviewed()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var accountId = await SeedAccountAsync(factory.Services);
        var notAFeeId = await SeedTransactionAsync(
            factory.Services, accountId, "REBUT", "FACTURA AIGUA", -45.20m);
        var ignoredId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSFER", "DONATIU ANONIM", 25);

        // Los gastos no se emparejan pero sí se pueden clasificar como no
        // cuota: MarkNotAFee acepta cualquier importe.
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
                service.ConfirmAsync(notAFeeId, treasurerId, [], learnAlias: false, treasurerId));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var expense = await db.BankTransactions.SingleAsync(t => t.Id == notAFeeId);
            expense.Amount = 45.20m;
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.MarkNotAFeeAsync(notAFeeId, treasurerId);
            await service.IgnoreAsync(ignoredId, treasurerId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                BankTransactionStatus.NotAFee,
                (await db.BankTransactions.SingleAsync(t => t.Id == notAFeeId)).Status);
            Assert.Equal(
                BankTransactionStatus.Ignored,
                (await db.BankTransactions.SingleAsync(t => t.Id == ignoredId)).Status);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.UndoAsync(notAFeeId);
            await service.UndoAsync(ignoredId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.BankTransactions.AllAsync(t => t.Status == BankTransactionStatus.Unreviewed));
        }
    }

    [Fact]
    public async Task LearnAlias_Twice_KeepsSingleAlias()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (jordiId, chargeId, firstId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 9, amount: 60, details: "JOAN VILA ROCA",
            firstName: "Jordi", lastName: "Vila Closa", email: "jordi@example.org");
        var accountId = await SingleAccountIdAsync(factory.Services);
        var secondId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF", "JOAN VILA ROCA", 60);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.ConfirmAsync(firstId, jordiId, [chargeId], learnAlias: true, treasurerId);
            await service.UndoAsync(firstId);
        }

        // El alias aprendido no se borra con Deshacer: confirmar el segundo
        // movimiento con learnAlias no crea un duplicado.
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.ConfirmAsync(secondId, jordiId, [chargeId], learnAlias: true, treasurerId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(1, await db.MemberPayerAliases.CountAsync(a => a.MemberId == jordiId));
        }
    }

    // Criterio 11: una secretaria sin tesorería recibe 403.
    [Theory]
    [InlineData("/Banking/Reconcile")]
    public async Task SecretaryWithoutTreasuryRole_GetsForbidden(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 2, roles: AppRole.Secretary);

        var response = await MembersTestHelper.SendAsync(client, HttpMethod.Get, url, secretaryId);

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReconcilePage_ShowsSuggestion_AndLinkFromIndex()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (_, _, _) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var accountId = await SingleAccountIdAsync(factory.Services);

        var html = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking/Reconcile?accountId={accountId}");

        Assert.Contains("Marta Puig Soler", html, StringComparison.Ordinal);
        Assert.Contains("Confirmar", html, StringComparison.Ordinal);
        Assert.Contains("Recordar este ordenante", html, StringComparison.Ordinal);

        var index = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking?accountId={accountId}");
        var menuLink = index.IndexOf("Revisar ingresos", StringComparison.Ordinal);
        Assert.True(menuLink >= 0, "El menú no muestra Revisar ingresos.");
        Assert.Contains(
            "nav-link__badge\">1</span>",
            index[menuLink..Math.Min(index.Length, menuLink + 300)],
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReconcilePage_InCatalan_ShowsCatalanTexts()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);

        var request = MembersTestHelper.Authed(HttpMethod.Get, "/Banking/Reconcile", treasurerId);
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Revisar ingressos", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfirmPost_WithoutHtmx_Redirects_AndPaysDebt()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, chargeId, transactionId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var accountId = await SingleAccountIdAsync(factory.Services);

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Banking/Reconcile?handler=Confirm",
            new Dictionary<string, string?>
            {
                ["transactionId"] = transactionId.ToString(),
                ["accountId"] = accountId.ToString(),
                ["memberId"] = martaId.ToString(),
                ["chargeIds"] = chargeId.ToString(),
                ["learnAlias"] = "true",
                ["minScore"] = "0.9",
            });

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                BankTransactionStatus.Matched,
                (await db.BankTransactions.SingleAsync(t => t.Id == transactionId)).Status);
            var state = await ChargeStateAsync(factory.Services, chargeId);
            Assert.Equal(FeeChargeStatus.Paid, state.Status);
        }
    }

    [Fact]
    public async Task ConfirmPost_WithHtmx_ReturnsSummaryRow()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, chargeId, transactionId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var accountId = await SingleAccountIdAsync(factory.Services);

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client,
            treasurerId,
            "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("chargeIds", chargeId.ToString()),
                new("learnAlias", "true"),
                new("minScore", "0.9"),
            });

        response.EnsureSuccessStatusCode();
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Deshacer", html, StringComparison.Ordinal);
        Assert.Contains("Marta Puig Soler", html, StringComparison.Ordinal);
    }

    // Revisión punto 2 (página): 65 € sobre 60 € muestra el error traducido
    // con la casilla de pago de más; al reintentar con ella, confirma.
    [Fact]
    public async Task ConfirmPost_Overpayment_OffersRetry_AndRetryConfirms()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 65);

        List<KeyValuePair<string, string?>> Fields(bool overpay) => new()
        {
            new("transactionId", transactionId.ToString()),
            new("accountId", accountId.ToString()),
            new("memberId", memberId.ToString()),
            new("chargeIds", chargeId.ToString()),
            new("learnAlias", "true"),
            new("minScore", "0.9"),
            new("allowOverpayment", overpay ? "true" : "false"),
        };

        var first = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", Fields(false));
        first.EnsureSuccessStatusCode();
        var firstHtml = await MembersTestHelper.ReadHtmlAsync(first);
        Assert.Contains("sobran", firstHtml, StringComparison.Ordinal);
        Assert.Contains("Aceptar el pago de más", firstHtml, StringComparison.Ordinal);

        var retry = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", Fields(true));
        retry.EnsureSuccessStatusCode();
        Assert.Contains("Deshacer", await MembersTestHelper.ReadHtmlAsync(retry), StringComparison.Ordinal);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(65, await db.FeePayments.Select(p => p.Amount).SingleAsync());
        }
    }

    // Revisión punto 2 sin JS: el primer POST devuelve la página (200) con
    // el error y el reintento; el segundo confirma y redirige.
    [Fact]
    public async Task ConfirmPost_Overpayment_WithoutJavaScript_Retries()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var transactionId = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 65);

        Dictionary<string, string?> Fields(bool overpay) => new()
        {
            ["transactionId"] = transactionId.ToString(),
            ["accountId"] = accountId.ToString(),
            ["memberId"] = memberId.ToString(),
            ["chargeIds"] = chargeId.ToString(),
            ["learnAlias"] = "true",
            ["minScore"] = "0.9",
            ["allowOverpayment"] = overpay ? "true" : "false",
        };

        var first = await ChargesTestHelper.PostFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", Fields(false));
        Assert.Equal(System.Net.HttpStatusCode.OK, first.StatusCode);
        var firstHtml = await MembersTestHelper.ReadHtmlAsync(first);
        Assert.Contains("Aceptar el pago de más", firstHtml, StringComparison.Ordinal);

        var retry = await ChargesTestHelper.PostFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", Fields(true));
        Assert.Equal(System.Net.HttpStatusCode.Redirect, retry.StatusCode);

        var state = await ChargeStateAsync(factory.Services, chargeId);
        Assert.Equal(FeeChargeStatus.Paid, state.Status);
    }

    // Revisión punto 3: confirmar dos veces (doble envío) enseña el estado
    // en catalán con cultura ca (nada de ex.Message en castellano).
    [Fact]
    public async Task ConfirmPost_AlreadyReviewed_InCatalan_ShowsCatalanError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, chargeId, transactionId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var accountId = await SingleAccountIdAsync(factory.Services);

        List<KeyValuePair<string, string?>> Fields() => new()
        {
            new("transactionId", transactionId.ToString()),
            new("accountId", accountId.ToString()),
            new("memberId", martaId.ToString()),
            new("chargeIds", chargeId.ToString()),
            new("learnAlias", "false"),
            new("minScore", "0.9"),
            new("allowOverpayment", "false"),
        };

        var first = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", Fields());
        first.EnsureSuccessStatusCode();

        var second = await ReconcileTestHelper.PostHtmxFormAsync(
            client, treasurerId, "/Banking/Reconcile?handler=Confirm", Fields(), culture: "ca");
        second.EnsureSuccessStatusCode();
        var html = await MembersTestHelper.ReadHtmlAsync(second);
        Assert.Contains("Assignat a Marta Puig Soler", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Asignado a", html, StringComparison.Ordinal);
    }

    // Revisión punto 3 (mapeo): una deuda de otro socio muestra el texto
    // catalán correspondiente al código, no el mensaje del servicio.
    [Fact]
    public async Task ConfirmPost_WrongMemberDebt_InCatalan_ShowsMappedText()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var (martaId, _, transactionId) = await SeedMartaWithDebtAndIncomeAsync(
            factory.Services, memberNumber: 5, amount: 60, details: "MARTA PUIG SOLER");
        var otherId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "quim@example.org", number: 7,
            firstName: "Quim", lastName: "Roig Valls");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var otherCharge = await CreateChargeAsync(factory.Services, otherId, feeTypeId, amount: 60);
        var accountId = await SingleAccountIdAsync(factory.Services);

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client,
            treasurerId,
            "/Banking/Reconcile?handler=Confirm",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("accountId", accountId.ToString()),
                new("memberId", martaId.ToString()),
                new("chargeIds", otherCharge.ToString()),
                new("learnAlias", "false"),
                new("minScore", "0.9"),
                new("allowOverpayment", "false"),
            },
            culture: "ca");
        response.EnsureSuccessStatusCode();

        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("no és d'aquest soci", html, StringComparison.Ordinal);
        Assert.DoesNotContain("no es de este socio", html, StringComparison.Ordinal);
    }

    // Revisión punto 1 (masiva): dos homónimas empatan a 1,0 y el lote no
    // confirma; con un alias aprendido para una de ellas, sí. La página
    // avisa de la ambigüedad.
    [Fact]
    public async Task ConfirmAll_Homonyms_Skip_UntilAliasDecides()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var martaA = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "martaa@example.org", number: 5,
            firstName: "Marta", lastName: "Puig Soler");
        var martaB = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "martab@example.org", number: 6,
            firstName: "Marta", lastName: "Puig Soler");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeA = await CreateChargeAsync(factory.Services, martaA, feeTypeId, amount: 60);
        var chargeB = await CreateChargeAsync(factory.Services, martaB, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 60);

        ReconciliationBulkResult first;
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            first = await service.ConfirmAllAsync(accountId, minScore: 0.9, treasurerId);
        }

        Assert.Equal(0, first.Confirmed);
        Assert.Equal(1, first.Skipped);

        var html = await MembersTestHelper.GetStringAsync(
            factory.CreateClient(), treasurerId, $"/Banking/Reconcile?accountId={accountId}");
        Assert.Contains("varios socios", html, StringComparison.Ordinal);

        // Con un alias aprendido para A, el lote la confirma a ella.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.MemberPayerAliases.Add(new MemberPayerAlias { MemberId = martaA, Text = "marta puig soler" });
            await db.SaveChangesAsync();
        }

        await SeedTransactionAsync(
            factory.Services, accountId, "TRANSFER IMMEDIATA", "MARTA PUIG SOLER", 60);

        ReconciliationBulkResult second;
        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            second = await service.ConfirmAllAsync(accountId, minScore: 0.9, treasurerId);
        }

        // El alias ya resuelve también el primer ingreso: se confirman los
        // dos, cada uno con su socia.
        Assert.Equal(2, second.Confirmed);
        Assert.Equal(0, second.Skipped);
        var stateA = await ChargeStateAsync(factory.Services, chargeA);
        Assert.Equal(FeeChargeStatus.Paid, stateA.Status);
        var stateB = await ChargeStateAsync(factory.Services, chargeB);
        Assert.Equal(FeeChargeStatus.Paid, stateB.Status);
    }

    // Revisión punto 2: el umbral del formulario manda. Una sugerencia de
    // 0,95 (nombre + suma de dos deudas) no se confirma con umbral 1,0 y
    // sí con 0,9.
    [Fact]
    public async Task ConfirmAll_MinScoreOne_SkipsBelowOne()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF AL SEU FAVOR", "MARTA PUIG SOLER", 120);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            var strict = await service.ConfirmAllAsync(accountId, minScore: 1.0, treasurerId);
            Assert.Equal(0, strict.Confirmed);
            Assert.Equal(1, strict.Skipped);
            var lax = await service.ConfirmAllAsync(accountId, minScore: 0.9, treasurerId);
            Assert.Equal(1, lax.Confirmed);
        }
    }

    // Revisión punto 4: asignar JOAN VILA ROCA al socio A, deshacer y
    // asignarlo al B: el siguiente movimiento propone a B, no a A (el
    // deshacer olvida el alias que ya no usa nadie).
    [Fact]
    public async Task Undo_ForgetsAlias_ReassignToOtherMember()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberA = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "a@example.org", number: 7,
            firstName: "Pere", lastName: "Sans Gil");
        var memberB = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "b@example.org", number: 8,
            firstName: "Jordi", lastName: "Vila Closa");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeA = await CreateChargeAsync(factory.Services, memberA, feeTypeId, amount: 60);
        var chargeB1 = await CreateChargeAsync(factory.Services, memberB, feeTypeId, amount: 60);
        var chargeB2 = await CreateChargeAsync(factory.Services, memberB, feeTypeId, amount: 60);
        var accountId = await SeedAccountAsync(factory.Services);
        var txA = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF", "JOAN VILA ROCA", 60);
        var txB = await SeedTransactionAsync(
            factory.Services, accountId, "TRANSF", "JOAN VILA ROCA", 60);
        var txNext = await SeedTransactionAsync(
            factory.Services, accountId, "JOAN VILA ROCA", "QUOTA 2027", 60);

        using (var scope = factory.Services.CreateScope())
        {
            var service = Resolve(scope.ServiceProvider);
            await service.ConfirmAsync(txA, memberA, [chargeA], learnAlias: true, treasurerId);
            await service.UndoAsync(txA);
            await service.ConfirmAsync(txB, memberB, [chargeB1], learnAlias: true, treasurerId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.MemberPayerAliases.CountAsync(a => a.MemberId == memberA));
            Assert.Equal(1, await db.MemberPayerAliases.CountAsync(a => a.MemberId == memberB));

            var matcher = scope.ServiceProvider.GetRequiredService<IPaymentMatcher>();
            var candidates = await ReconciliationCandidates.LoadAsync(
                db, new DateOnly(2027, 4, 1));
            var next = await db.BankTransactions.SingleAsync(t => t.Id == txNext);
            var best = matcher.Suggest(next, candidates).FirstOrDefault();
            Assert.NotNull(best);
            Assert.Equal(memberB, best.MemberId);
            Assert.Contains(MatchReason.AliasMatch, best.Reasons);
        }

        _ = chargeB2;
    }

    // Revisión punto 4: no se aprenden alias de menos de 2 tokens ni de
    // pura jerga del banco, aunque se marque la casilla.
    [Fact]
    public async Task LearnAlias_RejectsJunk()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var accountId = await SeedAccountAsync(factory.Services);

        var junk = new[] { ("TRANSFERENCIA", ""), ("TRANSF", "VILA"), ("PAGO", "CUOTA") };
        foreach (var (movement, details) in junk)
        {
            var charge = await CreateChargeAsync(factory.Services, memberId, feeTypeId, amount: 60);
            var tx = await SeedTransactionAsync(factory.Services, accountId, movement, details, 60);
            using (var scope = factory.Services.CreateScope())
            {
                var service = Resolve(scope.ServiceProvider);
                await service.ConfirmAsync(tx, memberId, [charge], learnAlias: true, treasurerId);
            }
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.MemberPayerAliases.CountAsync(a => a.MemberId == memberId));
        }
    }

    private static IPaymentReconciliationService Resolve(IServiceProvider services) =>
        services.GetRequiredService<IPaymentReconciliationService>();

    private static async Task<(int MemberId, int ChargeId, int TransactionId)> SeedMartaWithDebtAndIncomeAsync(
        IServiceProvider services,
        int memberNumber,
        decimal amount,
        string details,
        string firstName = "Marta",
        string lastName = "Puig Soler",
        string email = "socia@example.org")
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(
            services, email: email, number: memberNumber, firstName: firstName, lastName: lastName);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(services);
        var chargeId = await CreateChargeAsync(services, memberId, feeTypeId, amount);
        var accountId = await SeedAccountAsync(services);
        var transactionId = await SeedTransactionAsync(
            services, accountId, "TRANSF AL SEU FAVOR", details, amount);
        return (memberId, chargeId, transactionId);
    }

    private static async Task<int> CreateChargeAsync(
        IServiceProvider services, int memberId, int feeTypeId, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        var charge = await service.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), "Cuota anual 2027");
        return charge.Id;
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

    private static async Task<int> SingleAccountIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankAccounts.Select(a => a.Id).SingleAsync();
    }

    private static async Task<int> SeedTransactionAsync(
        IServiceProvider services, int accountId, string movement, string details, decimal amount)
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
            BookingDate = new DateOnly(2027, 2, 20),
            ValueDate = new DateOnly(2027, 2, 20),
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

    private static async Task<int> CountPaymentsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeePayments.CountAsync();
    }

    private static async Task<FeeChargeState> ChargeStateAsync(IServiceProvider services, int chargeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.Id == chargeId);
        return FeeChargeStatusCalculator.Compute(charge, charge.Payments, new DateOnly(2027, 4, 1));
    }
}
