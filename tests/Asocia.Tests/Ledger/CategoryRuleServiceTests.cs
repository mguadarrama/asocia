using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Reglas aprendidas (tarea 213): lectura con las categorias compatibles y
// cambio o borrado con sus codigos de error. SQLite real y datos inventados.
[Collection("LedgerTests")]
public sealed class CategoryRuleServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static ICategorizationService Service(IServiceProvider services) =>
        services.GetRequiredService<ICategorizationService>();

    [Fact]
    public async Task GetRulesAsync_ReturnsRulesWithCompatibleCategories()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var expense = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var income = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Subvenciones", kind: LedgerCategoryKind.Income, sortOrder: 20);
        var transfer = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso", kind: LedgerCategoryKind.Transfer, sortOrder: 30);
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Antigua", isActive: false, sortOrder: 40);
        await SeedRuleAsync(factory.Services, expense, "REBUT", "AIGUA");
        await SeedRuleAsync(factory.Services, income, "TRANSFER");

        using var scope = factory.Services.CreateScope();
        var rules = await Service(scope.ServiceProvider).GetRulesAsync();

        Assert.Equal(2, rules.Count);
        var water = Assert.Single(rules, r => r.Rule.MovementKey == "REBUT");
        Assert.Equal("AIGUA", water.Rule.DetailsKey);
        Assert.Equal("Agua", water.Rule.Category?.Name);
        // Una regla de gastos solo ofrece gastos y traspasos, y no las inactivas.
        Assert.Equal(["Agua", "Traspaso"], water.Categories.Select(c => c.Name).ToArray());

        var donation = Assert.Single(rules, r => r.Rule.MovementKey == "TRANSFER");
        Assert.Equal(["Subvenciones", "Traspaso"], donation.Categories.Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task ChangeRuleCategoryAsync_ChangesTheRule()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var first = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var second = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Luz", sortOrder: 20);
        var ruleId = await SeedRuleAsync(factory.Services, first, "REBUT");

        using var scope = factory.Services.CreateScope();
        await Service(scope.ServiceProvider).ChangeRuleCategoryAsync(ruleId, second);

        var rules = await Service(scope.ServiceProvider).GetRulesAsync();
        Assert.Equal(second, Assert.Single(rules).Rule.CategoryId);
    }

    [Fact]
    public async Task ChangeRuleCategoryAsync_Errors_HaveTheirCode()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var expense = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var income = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Subvenciones", kind: LedgerCategoryKind.Income, sortOrder: 20);
        var inactive = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Antigua", isActive: false, sortOrder: 30);
        var ruleId = await SeedRuleAsync(factory.Services, expense, "REBUT");

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var mismatch = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ChangeRuleCategoryAsync(ruleId, income));
        Assert.Equal(CategorizationErrorCode.CategoryKindMismatch, mismatch.Code);

        var disabled = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ChangeRuleCategoryAsync(ruleId, inactive));
        Assert.Equal(CategorizationErrorCode.CategoryInactive, disabled.Code);

        var missingRule = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ChangeRuleCategoryAsync(9999, expense));
        Assert.Equal(CategorizationErrorCode.RuleNotFound, missingRule.Code);

        var missingCategory = await Assert.ThrowsAsync<CategorizationException>(() =>
            service.ChangeRuleCategoryAsync(ruleId, 9999));
        Assert.Equal(CategorizationErrorCode.CategoryNotFound, missingCategory.Code);
    }

    [Fact]
    public async Task DeleteRuleAsync_RemovesAndReportsMissing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var category = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var ruleId = await SeedRuleAsync(factory.Services, category, "REBUT");

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        Assert.True(await service.DeleteRuleAsync(ruleId));
        Assert.Empty(await service.GetRulesAsync());
        Assert.False(await service.DeleteRuleAsync(ruleId));
    }

    private static async Task<int> SeedRuleAsync(
        IServiceProvider services, int categoryId, string movementKey, string? detailsKey = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var rule = new CategoryRule
        {
            CategoryId = categoryId,
            MovementKey = movementKey,
            DetailsKey = detailsKey,
            CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.CategoryRules.Add(rule);
        await db.SaveChangesAsync();
        return rule.Id;
    }
}
