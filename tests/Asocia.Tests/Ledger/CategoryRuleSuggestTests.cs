using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Tests.Ledger;

// Suggest es una funcion pura sobre las reglas ya cargadas: no toca la base
// de datos. Criterios de prioridad, tipo y categoria activa.
public sealed class CategoryRuleSuggestTests
{
    [Fact]
    public void MovementAndDetails_BeatsMovementOnly()
    {
        using var db = NewContext();
        var service = NewService(db);
        var expense = Category(1, LedgerCategoryKind.Expense);
        var both = Category(2, LedgerCategoryKind.Expense);
        var transaction = Transaction(-10m, "REBUT", "ASSEGURANCA LOCAL");

        var rules = new List<CategoryRule>
        {
            Rule(1, expense, "REBUT", null),
            Rule(2, both, "REBUT", "ASSEGURANCA LOCAL"),
        };

        var suggested = service.Suggest(transaction, rules);

        Assert.NotNull(suggested);
        Assert.Equal(both.Id, suggested.Id);
    }

    [Fact]
    public void MovementOnly_WhenNoDetailsRule()
    {
        using var db = NewContext();
        var service = NewService(db);
        var expense = Category(1, LedgerCategoryKind.Expense);
        var transaction = Transaction(-10m, "REBUT", "ASSEGURANCA LOCAL");

        var rules = new List<CategoryRule> { Rule(1, expense, "REBUT", null) };

        var suggested = service.Suggest(transaction, rules);

        Assert.NotNull(suggested);
        Assert.Equal(expense.Id, suggested.Id);
    }

    [Fact]
    public void InactiveCategory_IsNotSuggested()
    {
        using var db = NewContext();
        var service = NewService(db);
        var inactive = Category(1, LedgerCategoryKind.Expense, isActive: false);
        var transaction = Transaction(-10m, "REBUT", "ASSEGURANCA LOCAL");

        var rules = new List<CategoryRule> { Rule(1, inactive, "REBUT", null) };

        Assert.Null(service.Suggest(transaction, rules));
    }

    [Fact]
    public void WrongKind_IsNotSuggested()
    {
        using var db = NewContext();
        var service = NewService(db);
        var income = Category(1, LedgerCategoryKind.Income);
        var transaction = Transaction(-10m, "REBUT", "ASSEGURANCA LOCAL");

        var rules = new List<CategoryRule> { Rule(1, income, "REBUT", null) };

        Assert.Null(service.Suggest(transaction, rules));
    }

    [Fact]
    public void InactiveDetailsRule_FallsBackToMovementOnly()
    {
        using var db = NewContext();
        var service = NewService(db);
        var expense = Category(1, LedgerCategoryKind.Expense);
        var inactive = Category(2, LedgerCategoryKind.Expense, isActive: false);
        var transaction = Transaction(-10m, "REBUT", "ASSEGURANCA LOCAL");

        var rules = new List<CategoryRule>
        {
            Rule(1, expense, "REBUT", null),
            Rule(2, inactive, "REBUT", "ASSEGURANCA LOCAL"),
        };

        var suggested = service.Suggest(transaction, rules);

        Assert.NotNull(suggested);
        Assert.Equal(expense.Id, suggested.Id);
    }

    [Fact]
    public void NoRules_ReturnsNull()
    {
        using var db = NewContext();
        var service = NewService(db);

        Assert.Null(service.Suggest(Transaction(-10m, "REBUT", ""), []));
    }

    // El caso de uso de Core montado con los adaptadores EF reales, como en
    // el contenedor.
    private static CategorizationService NewService(AsociaDbContext db) =>
        new(
            new EfBankMovementRepository(db),
            new EfLedgerCategoryRepository(db),
            new EfCategoryRuleRepository(db),
            new CategoryRuleQueryService(db),
            new EfUnitOfWork(db),
            TimeProvider.System);

    private static AsociaDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options);

    private static BankTransaction Transaction(decimal amount, string movement, string details) =>
        new()
        {
            Movement = movement,
            Details = details,
            Amount = amount,
        };

    private static LedgerCategory Category(int id, LedgerCategoryKind kind, bool isActive = true) =>
        new()
        {
            Id = id,
            Name = $"Categoria {id}",
            Kind = kind,
            IsActive = isActive,
        };

    private static CategoryRule Rule(
        int id, LedgerCategory category, string movement, string? details) =>
        new()
        {
            Id = id,
            CategoryId = category.Id,
            MovementKey = movement,
            DetailsKey = details,
            Category = category,
        };
}
