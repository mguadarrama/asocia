using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.UseCases;

// CashAccountService de Core con repositorios falsos.
// CashAccountServiceTests prueba con SQLite el guardado, los saldos y la
// comprobación de nombres repetidos.
public sealed class CashAccountUseCaseTests
{
    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task Create_ValidatesAndSaves()
    {
        var item = await _world.CashAccountService().CreateAsync(
            new CashAccountCommand(" Caixa principal ", 12.5m, new DateOnly(2027, 1, 1), true));

        var stored = Assert.Single(_world.Accounts.Accounts);
        Assert.Equal("Caixa principal", stored.Name);
        Assert.Equal(12.5m, stored.OpeningBalance);
        Assert.Equal(stored.Id, item.Id);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_InvalidValues_AreRejectedWithoutSaving()
    {
        var service = _world.CashAccountService();

        var noName = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand(" ", 0m, new DateOnly(2027, 1, 1), true)));
        var tooLong = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand(new string('a', 101), 0m, new DateOnly(2027, 1, 1), true)));
        var noDate = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand("Caixa", 0m, default, true)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(new CashAccountCommand("Caixa", 1.234m, new DateOnly(2027, 1, 1), true)));

        Assert.Equal(CashAccountErrorCode.NameRequired, noName.Code);
        Assert.Equal(CashAccountErrorCode.NameTooLong, tooLong.Code);
        Assert.Equal(CashAccountErrorCode.OpeningDateRequired, noDate.Code);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task CreateOrUpdate_Duplicate_IsRejected_AlsoWhenTheIndexCatchesIt()
    {
        _world.Accounts.AddAccount(1, name: "Caixa A");
        _world.Accounts.AddAccount(2, name: "Caixa B");

        var before = await Assert.ThrowsAsync<CashAccountException>(() =>
            _world.CashAccountService().UpdateAsync(
                2, new CashAccountCommand("Caixa A", 0m, new DateOnly(2027, 1, 1), true)));
        _world.Accounts.HideDuplicatesFromCheck = true;
        var onSave = await Assert.ThrowsAsync<CashAccountException>(() =>
            _world.CashAccountService().CreateAsync(
                new CashAccountCommand("Caixa A", 0m, new DateOnly(2027, 1, 1), true)));

        Assert.Equal(CashAccountErrorCode.NameDuplicate, before.Code);
        Assert.Equal(CashAccountErrorCode.NameDuplicate, onSave.Code);
    }

    [Fact]
    public async Task Update_Unknown_IsNotFound()
    {
        var error = await Assert.ThrowsAsync<CashAccountException>(() =>
            _world.CashAccountService().UpdateAsync(
                9, new CashAccountCommand("Caixa", 0m, new DateOnly(2027, 1, 1), true)));

        Assert.Equal(CashAccountErrorCode.NotFound, error.Code);
    }

    [Fact]
    public async Task ToggleActive_FlipsOrReturnsFalse()
    {
        var account = _world.Accounts.AddAccount(1);

        Assert.True(await _world.CashAccountService().ToggleActiveAsync(1));
        Assert.False(await _world.CashAccountService().ToggleActiveAsync(9));
        Assert.False(account.IsActive);
    }

    [Fact]
    public async Task Reads_AreForwardedToQueries()
    {
        await _world.CashAccountService().ListAsync();
        await _world.CashAccountService().GetAsync(3);

        Assert.Equal(["list", "get:3"], _world.AccountQueries.Calls);
    }
}
