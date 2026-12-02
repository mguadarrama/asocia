using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

// Lecturas de las páginas de cuotas (tarea 211): filtros, estado, totales,
// formularios y cuotas de un socio. SQLite real y datos inventados.
// El FakeTimeProvider de los tests fija «hoy» en 2027-04-01.
public sealed class FeeChargeQueryServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static IFeeChargeQueryService Query(IServiceProvider services) =>
        services.GetRequiredService<IFeeChargeQueryService>();

    [Fact]
    public async Task ListAsync_DefaultOpen_ShowsDueUnpaid_ExcludesSystemAccounts_AndTotals()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var systemId = await SeedSystemAccountAsync(factory.Services, number: 2);

        var dueId = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 3, 31));
        await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 5, 31));
        var paidId = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 2, 28));
        await SeedPaymentAsync(factory.Services, paidId, amount: 60);
        await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 1, 31),
            cancelled: true);
        await SeedChargeAsync(
            factory.Services, systemId, typeId, amount: 60, dueDate: new DateOnly(2027, 3, 31));

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).ListAsync(new FeeChargeListQuery());

        // El mes siguiente (mayo) todavía no vence y la cuenta técnica no es
        // socio: solo queda la cuota vencida y sin pagar.
        Assert.Equal(FeeChargeListStatus.Open, page.Status);
        Assert.Equal(dueId, Assert.Single(page.Rows).Id);
        Assert.Equal(1, page.Totals.Count);
        Assert.Equal(60, page.Totals.Amount);
        Assert.Equal(0, page.Totals.Paid);
        Assert.Equal(60, page.Totals.Pending);
        Assert.Contains(page.FeeTypes, t => t.Id == typeId);

        var all = await Query(scope.ServiceProvider)
            .ListAsync(new FeeChargeListQuery(Status: "all"));
        // El mes siguiente sigue sin contar hasta que vence (regla de la
        // página): quedan la vencida, la pagada y la anulada.
        Assert.Equal(3, all.Rows.Count);
        Assert.DoesNotContain(all.Rows, r => r.MemberId == systemId);
    }

    [Fact]
    public async Task ListAsync_StatusPaidAndOverdue_UseTheSameRulesAsThePage()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var paidId = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 2, 28));
        await SeedPaymentAsync(factory.Services, paidId, amount: 60);
        var overdueId = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 1, 31));

        using var scope = factory.Services.CreateScope();
        var paid = await Query(scope.ServiceProvider)
            .ListAsync(new FeeChargeListQuery(Status: "paid"));
        Assert.Equal(paidId, Assert.Single(paid.Rows).Id);

        var overdue = await Query(scope.ServiceProvider)
            .ListAsync(new FeeChargeListQuery(Status: "overdue"));
        var row = Assert.Single(overdue.Rows);
        Assert.Equal(overdueId, row.Id);
        Assert.True(row.Overdue);
        Assert.Equal(FeeChargeStatus.Pending, row.Status);
    }

    [Fact]
    public async Task ExportAsync_AppliesMemberAndYearFilter()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var one = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "una@example.org", number: 11);
        var two = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "dos@example.org", number: 12);
        await SeedChargeAsync(
            factory.Services, one, typeId, amount: 60,
            dueDate: new DateOnly(2027, 3, 31), periodStart: new DateOnly(2027, 1, 1));
        await SeedChargeAsync(
            factory.Services, two, typeId, amount: 60,
            dueDate: new DateOnly(2026, 12, 31), periodStart: new DateOnly(2026, 1, 1));

        using var scope = factory.Services.CreateScope();
        var rows = await Query(scope.ServiceProvider)
            .ExportAsync(new FeeChargeListQuery(Status: "all", Member: "11"));

        var row = Assert.Single(rows);
        Assert.Equal(one, row.MemberId);
        Assert.Equal("Marta Puig Soler", row.MemberName);

        var byYear = await Query(scope.ServiceProvider)
            .ExportAsync(new FeeChargeListQuery(Status: "all", Year: 2026));
        Assert.Equal(two, Assert.Single(byYear).MemberId);
    }

    [Fact]
    public async Task GetChargeAsync_ReturnsPaymentsAndPending_OrNull()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var chargeId = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 3, 31));
        await SeedPaymentAsync(factory.Services, chargeId, amount: 20);

        using var scope = factory.Services.CreateScope();
        var row = await Query(scope.ServiceProvider).GetChargeAsync(chargeId);

        Assert.NotNull(row);
        Assert.Equal(20, row.Paid);
        Assert.Equal(40, row.Pending);
        Assert.Equal(FeeChargeStatus.PartiallyPaid, row.Status);
        Assert.Equal(PaymentMethod.Cash, Assert.Single(row.Payments).Method);

        Assert.Null(await Query(scope.ServiceProvider).GetChargeAsync(999_999));
    }

    [Fact]
    public async Task GetCreateFormAsync_OnlyActiveRealMembers_AndNonPeriodicActiveTypes()
    {
        using var factory = CreateFactory();
        var active = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "activa@example.org", number: 1);
        var left = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baja@example.org", number: 2,
            leftOn: new DateOnly(2027, 1, 31));
        await SeedSystemAccountAsync(factory.Services, number: 3);
        var entry = await ChargesTestHelper.SeedFeeTypeAsync(
            factory.Services, name: "Cuota de ingreso", kind: FeeKind.Entry,
            period: FeePeriod.None, amount: 30);
        await ChargesTestHelper.SeedFeeTypeAsync(factory.Services, name: "Cuota anual");

        using var scope = factory.Services.CreateScope();
        var form = await Query(scope.ServiceProvider).GetCreateFormAsync();

        Assert.Equal(active, Assert.Single(form.Members).Id);
        Assert.DoesNotContain(form.Members, m => m.Id == left);
        Assert.Equal(entry, Assert.Single(form.FeeTypes).Id);
    }

    [Fact]
    public async Task GetGenerateFormAsync_PreviewsHowManyChargesWillBeCreated()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var active = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "activa@example.org", number: 1,
            joinedOn: new DateOnly(2026, 12, 1));
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "segunda@example.org", number: 2,
            joinedOn: new DateOnly(2026, 12, 1));
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tarde@example.org", number: 3,
            joinedOn: new DateOnly(2027, 6, 1));
        await SeedChargeAsync(
            factory.Services, active, typeId, amount: 60,
            dueDate: new DateOnly(2027, 3, 31), periodStart: new DateOnly(2027, 1, 1));

        using var scope = factory.Services.CreateScope();
        var form = await Query(scope.ServiceProvider)
            .GetGenerateFormAsync(typeId, 2027, "2027-01-01");

        Assert.True(form.HasPreview);
        Assert.Equal(typeId, form.SelectedType!.Id);
        Assert.Equal(new DateOnly(2027, 1, 1), form.SelectedRange!.Start);
        Assert.Equal(1, form.ToCreate);
        Assert.Equal(1, form.AlreadyExisted);

        // Sin periodo elegido no hay vista previa, pero sí los periodos.
        var withoutRange = await Query(scope.ServiceProvider)
            .GetGenerateFormAsync(typeId, 2027, periodStart: null);
        Assert.False(withoutRange.HasPreview);
        Assert.Single(withoutRange.PeriodRanges);
    }

    [Fact]
    public async Task GetByMemberAsync_OrdersByDueDate_AndDoesNotCountCancelledInTotal()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var later = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 40, dueDate: new DateOnly(2027, 5, 31));
        var earlier = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 3, 31));
        var cancelled = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 99, dueDate: new DateOnly(2027, 1, 31),
            cancelled: true);

        using var scope = factory.Services.CreateScope();
        var result = await Query(scope.ServiceProvider).GetByMemberAsync(memberId);

        // La ficha del socio enseña también las anuladas, en orden de
        // vencimiento; para el total pendiente no cuentan.
        Assert.Equal(new[] { cancelled, earlier, later }, result.Rows.Select(r => r.Id));
        Assert.Equal(100, result.TotalPending);
    }

    [Fact]
    public async Task GetPaymentBankTransactionIdAsync_ReturnsTheMovementOrNull()
    {
        using var factory = CreateFactory();
        var typeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 1);
        var chargeId = await SeedChargeAsync(
            factory.Services, memberId, typeId, amount: 60, dueDate: new DateOnly(2027, 3, 31));
        var cashPayment = await SeedPaymentAsync(factory.Services, chargeId, amount: 10);
        var transactionId = await SeedBankTransactionAsync(factory.Services, amount: 10);
        var bankPayment = await SeedPaymentAsync(
            factory.Services, chargeId, amount: 10, bankTransactionId: transactionId);

        using var scope = factory.Services.CreateScope();
        var query = Query(scope.ServiceProvider);
        Assert.Null(await query.GetPaymentBankTransactionIdAsync(cashPayment));
        Assert.Equal(transactionId, await query.GetPaymentBankTransactionIdAsync(bankPayment));
        Assert.Null(await query.GetPaymentBankTransactionIdAsync(999_999));
    }

    private static async Task<int> SeedSystemAccountAsync(IServiceProvider services, int number)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: $"tecnica{number}@example.org");
        member.MemberNumber = number;
        member.IsSystemAccount = true;
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member.Id;
    }

    private static async Task<int> SeedChargeAsync(
        IServiceProvider services,
        int memberId,
        int feeTypeId,
        decimal amount,
        DateOnly dueDate,
        DateOnly? periodStart = null,
        bool cancelled = false)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = TestData.FeeCharge(
            memberId, feeTypeId, amount: amount,
            periodStart: periodStart ?? new DateOnly(dueDate.Year, dueDate.Month, 1),
            dueDate: dueDate);
        if (cancelled)
        {
            charge.CancelledAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);
            charge.CancelReason = "Generada por error";
        }

        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();
        return charge.Id;
    }

    private static async Task<int> SeedPaymentAsync(
        IServiceProvider services,
        int chargeId,
        decimal amount,
        int? bankTransactionId = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var payment = TestData.FeePayment(chargeId, amount);
        payment.Method = PaymentMethod.Cash;
        payment.BankTransactionId = bankTransactionId;
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();
        return payment.Id;
    }

    private static async Task<int> SeedBankTransactionAsync(
        IServiceProvider services, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = new DateOnly(2027, 2, 20),
            ValueDate = new DateOnly(2027, 2, 20),
            Movement = "TRANSF AL SEU FAVOR",
            Details = "MARTA PUIG SOLER",
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }
}
