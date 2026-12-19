using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.UseCases;

// CashBookService de Core con repositorios falsos y los casos de uso reales
// de Fees (FeeChargeService y ReceiptService sobre FeesWorld).
// CashBookServiceTests, ReceiptServiceTests y CashEntriesApiTests prueban lo
// mismo contra SQLite.
public sealed class CashBookUseCaseTests
{
    private static readonly DateOnly Day = new(2027, 3, 15);

    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task AddEntry_SavesInsideOneTransaction()
    {
        _world.Accounts.AddAccount(1);
        _world.Categories.AddCategory(5, LedgerCategoryKind.Expense);

        var entry = await _world.CashBookService().AddEntryAsync(
            new CashEntryCreateCommand(1, Day, "  Ferreteria ", -12.30m, 5, 7));

        Assert.Same(entry, Assert.Single(_world.Entries.Entries));
        Assert.NotEqual(0, entry.Id);
        Assert.Equal("Ferreteria", entry.Description);
        Assert.Equal(7, entry.CreatedByMemberId);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, entry.CreatedAtUtc);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.Equal(1, _world.UnitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task AddEntry_InvalidTargets_AreRejectedWithoutSaving()
    {
        _world.Accounts.AddAccount(1);
        _world.Accounts.AddAccount(2, active: false);
        _world.Categories.AddCategory(5, LedgerCategoryKind.Income);
        _world.Categories.AddCategory(6, LedgerCategoryKind.Expense, active: false);
        var service = _world.CashBookService();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.AddEntryAsync(9, Day, "X", 1m, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AddEntryAsync(2, Day, "X", 1m, null, null));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.AddEntryAsync(1, Day, "X", 1m, 99, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AddEntryAsync(1, Day, "X", -1m, 6, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AddEntryAsync(1, Day, "X", -1m, 5, null));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.AddEntryAsync(1, Day, "X", 0m, null, null));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.AddEntryAsync(1, Day, " ", 1m, null, null));

        Assert.Empty(_world.Entries.Entries);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task AddEntry_TransferCategory_ValidForBothSigns()
    {
        _world.Accounts.AddAccount(1);
        _world.Categories.AddCategory(5, LedgerCategoryKind.Transfer);

        await _world.CashBookService().AddEntryAsync(1, Day, "Al banc", -50m, 5, null);
        await _world.CashBookService().AddEntryAsync(1, Day, "Del banc", 50m, 5, null);

        Assert.Equal(2, _world.Entries.Entries.Count);
    }

    [Fact]
    public async Task UpdateEntry_FeeEntry_KeepsAmountAndDateButAcceptsDescription()
    {
        _world.Accounts.AddAccount(1);
        var entry = _world.Entries.AddEntry(10, 1, 20m, feePaymentId: 9001, date: Day);
        var service = _world.CashBookService();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateEntryAsync(10, Day, "Quota", 25m, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateEntryAsync(10, Day.AddDays(1), "Quota", 20m, null));
        var updated = await service.UpdateEntryAsync(
            new CashEntryUpdateCommand(10, Day, " Quota de marc ", 20m, null));

        Assert.Same(entry, updated);
        Assert.Equal("Quota de marc", entry.Description);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, entry.UpdatedAtUtc);
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.UpdateEntryAsync(99, Day, "X", 1m, null));
    }

    [Fact]
    public async Task DeleteEntry_PlainEntry_OnlyRemovesTheEntry()
    {
        var entry = _world.Entries.AddEntry(10, 1, -5m);

        await _world.CashBookService().DeleteEntryAsync(10);

        Assert.Contains(entry, _world.Entries.Removed);
        Assert.Empty(_world.Fees.Charges.RemovedPayments);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _world.CashBookService().DeleteEntryAsync(10));
    }

    [Fact]
    public async Task RecordFeeCashPayment_SpreadsOverMonthsAndOverpaysTheLast()
    {
        _world.Fees.Members.AddMember(1);
        _world.Accounts.AddAccount(1);
        var march = _world.Fees.Charge(1, 20m, periodStart: new DateOnly(2027, 3, 1), recurring: true);
        var april = _world.Fees.Charge(1, 20m, periodStart: new DateOnly(2027, 4, 1), recurring: true);
        _world.ChargeOrder.Order.AddRange([march.Id, april.Id, march.Id]);

        var created = await WithCulture("es-ES", () => _world.CashBookService().RecordFeeCashPaymentAsync(
            new CashFeePaymentCommand(1, new DateOnly(2027, 3, 1), 45m, Day, 1, 7)));

        Assert.Equal(3, created.Count);
        Assert.Equal([20m, 20m, 5m], created.Select(e => e.Amount));
        Assert.All(created, e => Assert.Equal(1, e.CashAccountId));
        Assert.All(created, e => Assert.Equal(7, e.CreatedByMemberId));
        Assert.All(created, e => Assert.NotNull(e.FeePaymentId));
        Assert.Equal(25m, april.PaidAmount());
        Assert.Equal(20m, march.PaidAmount());
        Assert.All(march.Payments.Concat(april.Payments), p => Assert.Equal(PaymentMethod.Cash, p.Method));
        Assert.StartsWith("Cuota ", created[0].Description);
        Assert.Equal(3, _world.Entries.Entries.Count);

        // Todo en una sola transacción: los pagos de FeeChargeService se unen
        // a la de la caja, y los recibos de las dos cuotas pagadas se emiten.
        Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.True(_world.UnitOfWork.NestedTransactionsBegun > 0);
        Assert.Equal(2, _world.Fees.Receipts.Receipts.Count(r => r.Status == ReceiptStatus.Issued));
    }

    [Fact]
    public async Task RecordFeeCashPayment_InvalidInput_IsRejectedWithoutPayments()
    {
        _world.Fees.Members.AddMember(1);
        _world.Accounts.AddAccount(1);
        _world.Accounts.AddAccount(2, active: false);
        var service = _world.CashBookService();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.RecordFeeCashPaymentAsync(1, Day, 0m, Day, 1, 7));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.RecordFeeCashPaymentAsync(1, Day, 1.001m, Day, 1, 7));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.RecordFeeCashPaymentAsync(1, Day, 10m, Day, 9, 7));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordFeeCashPaymentAsync(1, Day, 10m, Day, 2, 7));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.RecordFeeCashPaymentAsync(99, Day, 10m, Day, 1, 7));

        // Sin deudas que pagar no se reparte nada.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RecordFeeCashPaymentAsync(1, Day, 10m, Day, 1, 7));

        Assert.Empty(_world.Entries.Entries);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task DeleteEntry_FeeEntry_RemovesThePaymentAndCancelsTheReceipt()
    {
        _world.Fees.Members.AddMember(1);
        _world.Accounts.AddAccount(1);
        var march = _world.Fees.Charge(1, 20m, periodStart: new DateOnly(2027, 3, 1), recurring: true);
        _world.ChargeOrder.Order.Add(march.Id);
        var entry = Assert.Single(await _world.CashBookService().RecordFeeCashPaymentAsync(
            1, new DateOnly(2027, 3, 1), 20m, Day, 1, 7));
        var receipt = Assert.Single(_world.Fees.Receipts.Receipts);
        Assert.Equal(ReceiptStatus.Issued, receipt.Status);

        await _world.CashBookService().DeleteEntryAsync(entry.Id);

        Assert.Contains(entry, _world.Entries.Removed);
        var removed = Assert.Single(_world.Fees.Charges.RemovedPayments);
        Assert.Equal(entry.FeePaymentId, removed.Id);
        Assert.Empty(march.Payments);
        Assert.Equal(ReceiptStatus.Cancelled, receipt.Status);
        Assert.Equal(2, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Reads_AreForwardedToQueries()
    {
        var service = _world.CashBookService();

        Assert.Equal(1m, await service.GetBalanceAsync(3, Day));
        Assert.Equal(2m, await service.GetTotalBalanceAsync(Day));
        Assert.Empty(await service.GetEntriesAsync(3));

        Assert.Equal(["balance:3:2027-03-15", "total:2027-03-15", "entries:3"], _world.CashBookQueries.Calls);
    }

    private static async Task<T> WithCulture<T>(string name, Func<Task<T>> action)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
        try
        {
            return await action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
