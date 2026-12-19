using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.UseCases;

// LedgerCategoryService de Core con repositorios falsos.
// LedgerCategoryServiceTests prueba con SQLite el guardado, el orden y la
// comprobación de nombres repetidos.
public sealed class LedgerCategoryUseCaseTests
{
    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task Create_TrimsNameAndSaves()
    {
        var item = await _world.LedgerCategoryService().CreateAsync(
            new LedgerCategoryCommand("  Aigua ", LedgerCategoryKind.Expense, 20, true));

        var stored = Assert.Single(_world.Categories.Categories);
        Assert.Equal("Aigua", stored.Name);
        Assert.Equal(LedgerCategoryKind.Expense, stored.Kind);
        Assert.Equal(stored.Id, item.Id);
        Assert.NotEqual(0, item.Id);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Theory]
    [InlineData("   ", LedgerCategoryErrorCode.NameRequired)]
    [InlineData("long", LedgerCategoryErrorCode.NameTooLong)]
    public async Task Create_InvalidName_IsRejectedBeforeSaving(string name, LedgerCategoryErrorCode expected)
    {
        var value = name == "long" ? new string('a', 101) : name;

        var error = await Assert.ThrowsAsync<LedgerCategoryException>(() =>
            _world.LedgerCategoryService().CreateAsync(
                new LedgerCategoryCommand(value, LedgerCategoryKind.Expense, 20, true)));

        Assert.Equal(expected, error.Code);
        Assert.Empty(_world.Categories.Categories);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_DuplicateName_IsRejectedBeforeSaving()
    {
        _world.Categories.AddCategory(1, name: "Llum");

        var error = await Assert.ThrowsAsync<LedgerCategoryException>(() =>
            _world.LedgerCategoryService().CreateAsync(
                new LedgerCategoryCommand("Llum", LedgerCategoryKind.Expense, 10, true)));

        Assert.Equal(LedgerCategoryErrorCode.NameDuplicate, error.Code);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_UniqueIndexOnSave_IsTranslatedToDuplicate()
    {
        _world.Categories.AddCategory(1, name: "Llum");
        _world.Categories.HideDuplicatesFromCheck = true;

        var error = await Assert.ThrowsAsync<LedgerCategoryException>(() =>
            _world.LedgerCategoryService().CreateAsync(
                new LedgerCategoryCommand("Llum", LedgerCategoryKind.Expense, 10, true)));

        Assert.Equal(LedgerCategoryErrorCode.NameDuplicate, error.Code);
    }

    [Fact]
    public async Task Update_KeepsKindAndRejectsUnknown()
    {
        var category = _world.Categories.AddCategory(1, LedgerCategoryKind.Income);

        var item = await _world.LedgerCategoryService().UpdateAsync(
            1, new LedgerCategoryUpdateCommand(" Donatius ", 5, false));
        var error = await Assert.ThrowsAsync<LedgerCategoryException>(() =>
            _world.LedgerCategoryService().UpdateAsync(9, new LedgerCategoryUpdateCommand("X", 1, true)));

        Assert.Equal("Donatius", category.Name);
        Assert.Equal(LedgerCategoryKind.Income, item.Kind);
        Assert.False(category.IsActive);
        Assert.Equal(LedgerCategoryErrorCode.NotFound, error.Code);
    }

    [Fact]
    public async Task Update_SameNameAsItself_IsNotDuplicate()
    {
        _world.Categories.AddCategory(1, name: "Llum");

        var item = await _world.LedgerCategoryService().UpdateAsync(
            1, new LedgerCategoryUpdateCommand("Llum", 30, true));

        Assert.Equal(30, item.SortOrder);
    }

    [Fact]
    public async Task ToggleActive_FlipsOrReturnsFalse()
    {
        var category = _world.Categories.AddCategory(1);

        Assert.True(await _world.LedgerCategoryService().ToggleActiveAsync(1));
        Assert.False(await _world.LedgerCategoryService().ToggleActiveAsync(9));

        Assert.False(category.IsActive);
        Assert.Equal(1, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Reads_AreForwardedToQueries()
    {
        var service = _world.LedgerCategoryService();

        await service.ListAsync();
        await service.GetAsync(4);
        await service.GetNextSortOrderAsync(LedgerCategoryKind.Transfer);

        Assert.Equal(["list", "get:4", "next:Transfer"], _world.CategoryQueries.Calls);
    }
}
