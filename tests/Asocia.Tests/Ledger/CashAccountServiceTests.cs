using Asocia.Core.Ledger;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Cajas de efectivo (tarea 213): lista con saldo, alta, edicion y
// activar/desactivar, con sus codigos de error. SQLite real y datos
// inventados.
[Collection("LedgerTests")]
public sealed class CashAccountServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static ICashAccountService Service(IServiceProvider services) =>
        services.GetRequiredService<ICashAccountService>();

    [Fact]
    public async Task ListAsync_ReturnsBalanceOfEachAccount()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var main = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Principal", openingBalance: 100);
        var second = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Sede", openingBalance: 20);

        using (var scope = factory.Services.CreateScope())
        {
            var cash = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            await cash.AddEntryAsync(main, new DateOnly(2027, 1, 10), "Entrada", 50, null, null);
            await cash.AddEntryAsync(main, new DateOnly(2027, 1, 11), "Salida", -30, null, null);
            await cash.AddEntryAsync(second, new DateOnly(2027, 1, 12), "Entrada", 5, null, null);
        }

        using var check = factory.Services.CreateScope();
        var rows = await Service(check.ServiceProvider).ListAsync();

        Assert.Equal(["Principal", "Sede"], rows.Select(r => r.Account.Name).ToArray());
        Assert.Equal(120, rows[0].Balance);
        Assert.Equal(25, rows[1].Balance);
        Assert.Equal(100, rows[0].Account.OpeningBalance);
    }

    [Fact]
    public async Task CreateAsync_AddsAccount_AndDuplicateIsRejected()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var created = await service.CreateAsync(new CashAccountCommand(
            "  Caja de la sede ", 250.50m, new DateOnly(2027, 1, 1), IsActive: true));

        Assert.Equal("Caja de la sede", created.Name);
        Assert.Equal(250.50m, created.OpeningBalance);
        Assert.Equal(new DateOnly(2027, 1, 1), created.OpeningDate);

        var duplicate = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand(
                "Caja de la sede", 0, new DateOnly(2027, 1, 1), true)));
        Assert.Equal(CashAccountErrorCode.NameDuplicate, duplicate.Code);
    }

    [Fact]
    public async Task CreateAsync_Errors_HaveTheirCode()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var required = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand(
                "  ", 0, new DateOnly(2027, 1, 1), true)));
        Assert.Equal(CashAccountErrorCode.NameRequired, required.Code);

        var tooLong = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand(
                new string('a', 101), 0, new DateOnly(2027, 1, 1), true)));
        Assert.Equal(CashAccountErrorCode.NameTooLong, tooLong.Code);

        var noDate = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.CreateAsync(new CashAccountCommand("Caja", 0, default, true)));
        Assert.Equal(CashAccountErrorCode.OpeningDateRequired, noDate.Code);

        // Los importes siguen siendo ArgumentException (regla de dinero
        // compartida con cuotas y banco).
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreateAsync(new CashAccountCommand(
                "Caja", 0.004m, new DateOnly(2027, 1, 1), true)));
    }

    [Fact]
    public async Task UpdateAsync_ChangesAccount_AndMissingIsNotFound()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var id = await CashTestHelper.SeedCashAccountAsync(factory.Services, name: "Principal");
        await CashTestHelper.SeedCashAccountAsync(factory.Services, name: "Sede");

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var updated = await service.UpdateAsync(id, new CashAccountCommand(
            "Principal corregida", 15, new DateOnly(2027, 2, 1), IsActive: false));

        Assert.Equal("Principal corregida", updated.Name);
        Assert.Equal(15, updated.OpeningBalance);
        Assert.False(updated.IsActive);

        var duplicate = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.UpdateAsync(id, new CashAccountCommand(
                "Sede", 15, new DateOnly(2027, 2, 1), true)));
        Assert.Equal(CashAccountErrorCode.NameDuplicate, duplicate.Code);

        var missing = await Assert.ThrowsAsync<CashAccountException>(() =>
            service.UpdateAsync(9999, new CashAccountCommand(
                "Otra", 0, new DateOnly(2027, 1, 1), true)));
        Assert.Equal(CashAccountErrorCode.NotFound, missing.Code);
    }

    [Fact]
    public async Task ToggleActiveAsync_FlipsAndReportsMissing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var id = await CashTestHelper.SeedCashAccountAsync(factory.Services, name: "Principal");

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        Assert.True(await service.ToggleActiveAsync(id));
        Assert.False((await service.GetAsync(id))!.IsActive);

        Assert.True(await service.ToggleActiveAsync(id));
        Assert.True((await service.GetAsync(id))!.IsActive);

        Assert.False(await service.ToggleActiveAsync(9999));
        Assert.Null(await service.GetAsync(9999));
    }
}
