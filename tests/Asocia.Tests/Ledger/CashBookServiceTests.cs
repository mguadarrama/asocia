using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Caja de efectivo: saldo, validaciones, cobro de cuota en efectivo y
// categorias de traspaso. Datos inventados.
[Collection("LedgerTests")]
public sealed class CashBookServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Balance_OpeningPlusEntries_AtEachDate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, openingBalance: 100, openingDate: new DateOnly(2027, 1, 1));

        await AddAsync(factory.Services, accountId, new DateOnly(2027, 1, 10), "Cuota de material", 50);
        await AddAsync(factory.Services, accountId, new DateOnly(2027, 1, 20), "Gasolina", -20);
        await AddAsync(factory.Services, accountId, new DateOnly(2027, 2, 1), "Venta de camisetas", 5);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            Assert.Equal(100, await service.GetBalanceAsync(accountId, new DateOnly(2027, 1, 5)));
            Assert.Equal(150, await service.GetBalanceAsync(accountId, new DateOnly(2027, 1, 15)));
            Assert.Equal(130, await service.GetBalanceAsync(accountId, new DateOnly(2027, 1, 25)));
            Assert.Equal(135, await service.GetBalanceAsync(accountId, new DateOnly(2027, 2, 28)));
            Assert.Equal(135, await service.GetTotalBalanceAsync(new DateOnly(2027, 3, 1)));
        }
    }

    [Fact]
    public async Task AddEntry_ZeroAmount_IsRejected()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.AddEntryAsync(
                accountId, new DateOnly(2027, 1, 15), "Sin importe", 0, null, null));
        Assert.Empty(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
    }

    [Fact]
    public async Task RecordFeeCashPayment_MarksMonthPaid_LinksEntry_AndDeletingUndoesPayment()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 4, 1));

        var april = new DateOnly(2027, 4, 1);
        var entry = await RecordFeeAsync(
            factory.Services, accountId, memberId, april, 30, new DateOnly(2027, 4, 5));

        Assert.NotNull(entry.FeePaymentId);
        Assert.Equal(30, entry.Amount);
        Assert.Contains("Cuota", entry.Description, StringComparison.Ordinal);
        // El nombre no se copia: la vista de Caja lo saca de la ficha
        // enlazada por el pago, y al anonimizar desaparece solo.
        Assert.DoesNotContain("Marta", entry.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("Puig", entry.Description, StringComparison.Ordinal);

        var paidCharge = await CashTestHelper.LoadMonthlyChargeAsync(factory.Services, memberId, april);
        Assert.Equal(30, paidCharge.Payments.Sum(p => p.Amount));
        Assert.All(paidCharge.Payments, p => Assert.Equal(PaymentMethod.Cash, p.Method));
        Assert.Equal(30, await BalanceAsync(factory.Services, accountId, new DateOnly(2027, 5, 1)) - 100);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            await service.DeleteEntryAsync(entry.Id);
        }

        Assert.Empty(await CashTestHelper.LoadEntriesAsync(factory.Services, accountId));
        Assert.Null(await CashTestHelper.LoadPaymentAsync(factory.Services, entry.FeePaymentId!.Value));

        var pendingCharge = await CashTestHelper.LoadMonthlyChargeAsync(factory.Services, memberId, april);
        Assert.Empty(pendingCharge.Payments);
    }

    // Un cobro de 60 con cuota de 30 paga dos meses: dos apuntes, uno por
    // cada pago, con su mes.
    [Fact]
    public async Task RecordFeeCashPayment_CoveringTwoMonths_CreatesOneEntryPerPayment()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(
            factory.Services, amount: 30, joinedOn: new DateOnly(2027, 3, 1));
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 4, 1));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            var entries = await service.RecordFeeCashPaymentAsync(
                memberId, new DateOnly(2027, 3, 1), 60, new DateOnly(2027, 4, 5), accountId, memberId);
            Assert.Equal(2, entries.Count);
            Assert.All(entries, e => Assert.NotNull(e.FeePaymentId));
            Assert.Equal(60, entries.Sum(e => e.Amount));
        }

        var march = await CashTestHelper.LoadMonthlyChargeAsync(
            factory.Services, memberId, new DateOnly(2027, 3, 1));
        var april = await CashTestHelper.LoadMonthlyChargeAsync(
            factory.Services, memberId, new DateOnly(2027, 4, 1));
        Assert.Equal(30, march.Payments.Sum(p => p.Amount));
        Assert.Equal(30, april.Payments.Sum(p => p.Amount));
    }

    [Fact]
    public async Task UpdateFeeEntry_AmountOrDate_IsRejected_ButDescriptionIsAllowed()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);
        await EnsureChargesAsync(factory.Services, new DateOnly(2027, 4, 1));
        var entry = await RecordFeeAsync(
            factory.Services, accountId, memberId, new DateOnly(2027, 4, 1), 30, new DateOnly(2027, 4, 5));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.UpdateEntryAsync(
                    entry.Id, new DateOnly(2027, 4, 6), entry.Description, 30, null));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.UpdateEntryAsync(
                    entry.Id, entry.Date, entry.Description, 25, null));

            var updated = await service.UpdateEntryAsync(
                entry.Id, entry.Date, "Cuota de abril", 30, null);
            Assert.Equal("Cuota de abril", updated.Description);
            Assert.Equal(30, updated.Amount);
        }
    }

    [Fact]
    public async Task Category_ExpenseDoesNotFitIncome_TransferFitsBoth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var expense = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Gasolina", kind: LedgerCategoryKind.Expense);
        var transfer = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso al banco", kind: LedgerCategoryKind.Transfer, sortOrder: 20);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();

            // La categoria de gasto no vale para una entrada.
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.AddEntryAsync(
                    accountId, new DateOnly(2027, 1, 10), "Entrada con gasto", 20, expense, null));

            // La de traspaso vale para entrada y salida.
            await service.AddEntryAsync(
                accountId, new DateOnly(2027, 1, 10), "Del banco a la caja", 20, transfer, null);
            await service.AddEntryAsync(
                accountId, new DateOnly(2027, 1, 11), "De la caja al banco", -20, transfer, null);
        }

        var entries = await CashTestHelper.LoadEntriesAsync(factory.Services, accountId);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(transfer, e.CategoryId));
    }

    // Las categorias de traspaso también valen en el banco, con los dos
    // signos, y las reglas de traspaso se sugieren para ingresos y gastos.
    [Fact]
    public async Task Categorization_TransferCategory_WorksForBothSigns()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: Core.Members.AppRole.Treasurer);
        var transfer = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso", kind: LedgerCategoryKind.Transfer);

        var expenseId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -40m, movement: "REINTEGRAMENT", details: "CAPSA FORT");
        var incomeId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 40m, BankTransactionStatus.NotAFee,
            movement: "INGRES", details: "EFECTIU");

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
            await service.ClassifyAsync(expenseId, transfer, RuleScope.None, treasurerId);
            await service.ClassifyAsync(incomeId, transfer, RuleScope.MovementOnly, treasurerId);
        }

        Assert.Equal(
            transfer,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, expenseId)).CategoryId);
        Assert.Equal(
            transfer,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, incomeId)).CategoryId);

        var rules = await LedgerTestHelper.LoadRulesAsync(factory.Services);
        Assert.Single(rules);

        var anotherExpenseId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -15m, movement: "INGRES", details: "UN ALTRE");
        var anotherExpense = await LedgerTestHelper.LoadTransactionAsync(factory.Services, anotherExpenseId);
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICategorizationService>();
            Assert.Equal(transfer, service.Suggest(anotherExpense, rules)?.Id);
        }
    }

    private static async Task AddAsync(
        IServiceProvider services, int accountId, DateOnly date, string description, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
        await service.AddEntryAsync(accountId, date, description, amount, null, null);
    }

    private static async Task<CashEntry> RecordFeeAsync(
        IServiceProvider services,
        int accountId,
        int memberId,
        DateOnly month,
        decimal amount,
        DateOnly date)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
        var entries = await service.RecordFeeCashPaymentAsync(
            memberId, month, amount, date, accountId, memberId);
        return Assert.Single(entries);
    }

    private static async Task EnsureChargesAsync(IServiceProvider services, DateOnly today)
    {
        using var scope = services.CreateScope();
        var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
        await recurring.EnsureChargesAsync(today);
    }

    private static async Task<decimal> BalanceAsync(
        IServiceProvider services, int accountId, DateOnly date)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
        return await service.GetBalanceAsync(accountId, date);
    }
}
