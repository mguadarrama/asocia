using Asocia.Core.Ledger;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Categorias del libro (tarea 213): lecturas y comandos con sus codigos de
// error. SQLite real y datos inventados.
public sealed class LedgerCategoryServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static ILedgerCategoryService Service(IServiceProvider services) =>
        services.GetRequiredService<ILedgerCategoryService>();

    [Fact]
    public async Task ListAsync_OrdersByKindSortAndName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Luz", kind: LedgerCategoryKind.Expense, sortOrder: 20);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Agua", kind: LedgerCategoryKind.Expense, sortOrder: 10);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Subvenciones", kind: LedgerCategoryKind.Income, sortOrder: 30);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso", kind: LedgerCategoryKind.Transfer, sortOrder: 40);

        using var scope = factory.Services.CreateScope();
        var list = await Service(scope.ServiceProvider).ListAsync();

        Assert.Equal(
            ["Agua", "Luz", "Subvenciones", "Traspaso"],
            list.Select(c => c.Name).ToArray());
        Assert.All(list, c => Assert.True(c.IsActive));
    }

    [Fact]
    public async Task CreateAsync_AddsCategory_AndNextSortOrderIsTenMore()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var created = await service.CreateAsync(new LedgerCategoryCommand(
            "  Seguros  ", LedgerCategoryKind.Expense, SortOrder: 10, IsActive: true));

        Assert.Equal("Seguros", created.Name);
        Assert.Equal(LedgerCategoryKind.Expense, created.Kind);
        Assert.Equal(10, created.SortOrder);
        Assert.True(created.IsActive);
        Assert.Equal(20, await service.GetNextSortOrderAsync(LedgerCategoryKind.Expense));
        Assert.Equal(10, await service.GetNextSortOrderAsync(LedgerCategoryKind.Income));

        // El tipo de la categoria manda: el orden se cuenta por tipo.
        await service.CreateAsync(new LedgerCategoryCommand(
            "Cuotas", LedgerCategoryKind.Income, SortOrder: 40, IsActive: true));
        Assert.Equal(50, await service.GetNextSortOrderAsync(LedgerCategoryKind.Income));

        var loaded = await service.GetAsync(created.Id);
        Assert.Equal("Seguros", loaded?.Name);
    }

    [Fact]
    public async Task UpdateAsync_ChangesNameSortAndActive_ButKeepsKind()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var id = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Agua", kind: LedgerCategoryKind.Expense);

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var updated = await service.UpdateAsync(
            id, new LedgerCategoryUpdateCommand("Agua y luz", 25, IsActive: false));

        Assert.Equal("Agua y luz", updated.Name);
        Assert.Equal(25, updated.SortOrder);
        Assert.False(updated.IsActive);
        Assert.Equal(LedgerCategoryKind.Expense, updated.Kind);
        Assert.Equal(LedgerCategoryKind.Expense, (await service.GetAsync(id))!.Kind);
    }

    [Fact]
    public async Task UpdateAsync_Errors_HaveTheirCode()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var id = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Luz", sortOrder: 20);

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var duplicate = await Assert.ThrowsAsync<LedgerCategoryException>(() =>
            service.UpdateAsync(id, new LedgerCategoryUpdateCommand("Luz", 10, true)));
        Assert.Equal(LedgerCategoryErrorCode.NameDuplicate, duplicate.Code);

        var missing = await Assert.ThrowsAsync<LedgerCategoryException>(() =>
            service.UpdateAsync(9999, new LedgerCategoryUpdateCommand("Otra", 10, true)));
        Assert.Equal(LedgerCategoryErrorCode.NotFound, missing.Code);
    }
}
