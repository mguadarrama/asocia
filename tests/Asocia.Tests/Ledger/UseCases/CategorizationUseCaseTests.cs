using Asocia.Core.Banking;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.UseCases;

// CategorizationService de Core (clasificación y reglas) con repositorios
// falsos. CategorizationServiceTests, CategoryRuleServiceTests,
// CategoryRuleSuggestTests y las pruebas de la API lo prueban contra SQLite.
public sealed class CategorizationUseCaseTests
{
    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task Classify_SetsCategoryAndLearnsRuleInOneTransaction()
    {
        var category = _world.Categories.AddCategory(5, LedgerCategoryKind.Expense);
        var transaction = _world.BankTransactions.AddTransaction(
            1, -30m, movement: "rebut  aigua", details: "Companyia inventada");

        await _world.CategorizationService().ClassifyAsync(1, 5, RuleScope.MovementAndDetails, 7);

        Assert.Equal(category.Id, transaction.CategoryId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(7, transaction.ReviewedByMemberId);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, transaction.ReviewedAtUtc);
        var rule = Assert.Single(_world.Rules.Rules);
        Assert.Equal("REBUT AIGUA", rule.MovementKey);
        Assert.Equal("COMPANYIA INVENTADA", rule.DetailsKey);
        Assert.NotEqual(0, rule.Id);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.Equal(1, _world.UnitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task Classify_ExistingRule_IsUpdatedNotDuplicated()
    {
        var old = _world.Categories.AddCategory(5, LedgerCategoryKind.Expense);
        _world.Categories.AddCategory(6, LedgerCategoryKind.Expense);
        var rule = _world.Rules.AddRule(1, old, "REBUT");
        _world.BankTransactions.AddTransaction(1, -30m, movement: "REBUT", details: "");

        // Mes dades vacío: la regla de «Moviment y Mes dades» se guarda como
        // regla de Moviment y coincide con la que ya existía.
        await _world.CategorizationService().ClassifyAsync(1, 6, RuleScope.MovementAndDetails, 7);

        Assert.Same(rule, Assert.Single(_world.Rules.Rules));
        Assert.Equal(6, rule.CategoryId);
    }

    [Fact]
    public async Task Classify_WithoutMovement_DoesNotLearn()
    {
        _world.Categories.AddCategory(5, LedgerCategoryKind.Income);
        _world.BankTransactions.AddTransaction(
            1, 30m, BankTransactionStatus.NotAFee, movement: "  ", details: "Donatiu");

        await _world.CategorizationService().ClassifyAsync(1, 5, RuleScope.MovementOnly, 7);

        Assert.Empty(_world.Rules.Rules);
    }

    [Theory]
    [InlineData(99, 5, CategorizationErrorCode.TransactionNotFound)]
    [InlineData(2, 5, CategorizationErrorCode.TransactionNotClassifiable)]
    [InlineData(3, 5, CategorizationErrorCode.TransactionNotClassifiable)]
    [InlineData(1, 99, CategorizationErrorCode.CategoryNotFound)]
    [InlineData(1, 6, CategorizationErrorCode.CategoryInactive)]
    [InlineData(1, 7, CategorizationErrorCode.CategoryKindMismatch)]
    public async Task Classify_Invalid_IsRejectedWithoutSaving(
        int transactionId, int categoryId, CategorizationErrorCode expected)
    {
        _world.Categories.AddCategory(5, LedgerCategoryKind.Expense);
        _world.Categories.AddCategory(6, LedgerCategoryKind.Expense, active: false);
        _world.Categories.AddCategory(7, LedgerCategoryKind.Income);
        _world.BankTransactions.AddTransaction(1, -10m);
        _world.BankTransactions.AddTransaction(2, 10m, BankTransactionStatus.Unreviewed);
        _world.BankTransactions.AddTransaction(3, -10m, BankTransactionStatus.Matched);

        var error = await Assert.ThrowsAsync<CategorizationException>(() =>
            _world.CategorizationService().ClassifyAsync(transactionId, categoryId, RuleScope.MovementOnly, 7));

        Assert.Equal(expected, error.Code);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Classify_TransferCategory_ValidForIncomeAndExpense()
    {
        _world.Categories.AddCategory(5, LedgerCategoryKind.Transfer);
        var expense = _world.BankTransactions.AddTransaction(1, -10m);
        var income = _world.BankTransactions.AddTransaction(2, 10m, BankTransactionStatus.NotAFee);

        await _world.CategorizationService().ClassifyAsync(1, 5, RuleScope.None, 7);
        await _world.CategorizationService().ClassifyAsync(2, 5, RuleScope.None, 7);

        Assert.Equal(5, expense.CategoryId);
        Assert.Equal(5, income.CategoryId);
        Assert.Empty(_world.Rules.Rules);
    }

    [Fact]
    public async Task ApplySuggestions_ClassifiesOnlyPendingWithSuggestion()
    {
        var water = _world.Categories.AddCategory(5, LedgerCategoryKind.Expense);
        var gifts = _world.Categories.AddCategory(6, LedgerCategoryKind.Income);
        _world.Rules.AddRule(1, water, "REBUT");
        _world.Rules.AddRule(2, gifts, "DONATIU");
        var pendingExpense = _world.BankTransactions.AddTransaction(1, -10m, movement: "Rebut");
        var notAFee = _world.BankTransactions.AddTransaction(2, 20m, BankTransactionStatus.NotAFee, movement: "Donatiu");
        var unreviewedIncome = _world.BankTransactions.AddTransaction(3, 20m, movement: "Donatiu");
        var noRule = _world.BankTransactions.AddTransaction(4, -10m, movement: "Altres");

        var count = await _world.CategorizationService().ApplySuggestionsAsync(7);

        Assert.Equal(2, count);
        Assert.Equal(5, pendingExpense.CategoryId);
        Assert.Equal(6, notAFee.CategoryId);
        Assert.Null(unreviewedIncome.CategoryId);
        Assert.Null(noRule.CategoryId);
        Assert.Equal(BankTransactionStatus.Categorized, notAFee.Status);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Unclassify_ReturnsToPreviousStateAndIsIdempotent()
    {
        var expense = _world.BankTransactions.AddTransaction(1, -10m, BankTransactionStatus.Categorized);
        expense.CategoryId = 5;
        expense.ReviewedByMemberId = 7;
        expense.ReviewedAtUtc = DateTime.UtcNow;
        var income = _world.BankTransactions.AddTransaction(2, 10m, BankTransactionStatus.Categorized);
        income.CategoryId = 6;
        income.ReviewedByMemberId = 7;
        var service = _world.CategorizationService();

        await service.UnclassifyAsync(1);
        await service.UnclassifyAsync(2);
        await service.UnclassifyAsync(2);

        Assert.Equal(BankTransactionStatus.Unreviewed, expense.Status);
        Assert.Null(expense.ReviewedByMemberId);
        Assert.Null(expense.ReviewedAtUtc);
        Assert.Equal(BankTransactionStatus.NotAFee, income.Status);
        Assert.Equal(7, income.ReviewedByMemberId);
        Assert.Equal(2, _world.UnitOfWork.SaveCount);
        var error = await Assert.ThrowsAsync<CategorizationException>(() => service.UnclassifyAsync(99));
        Assert.Equal(CategorizationErrorCode.TransactionNotFound, error.Code);
    }

    [Fact]
    public async Task ChangeRuleCategory_RespectsKindAndActiveState()
    {
        var expense = _world.Categories.AddCategory(5, LedgerCategoryKind.Expense);
        var transfer = _world.Categories.AddCategory(6, LedgerCategoryKind.Transfer);
        _world.Categories.AddCategory(7, LedgerCategoryKind.Income);
        _world.Categories.AddCategory(8, LedgerCategoryKind.Expense, active: false);
        var expenseRule = _world.Rules.AddRule(1, expense, "REBUT");
        var transferRule = _world.Rules.AddRule(2, transfer, "TRASPAS");
        var service = _world.CategorizationService();

        var mismatch = await Assert.ThrowsAsync<CategorizationException>(() => service.ChangeRuleCategoryAsync(1, 7));
        var inactive = await Assert.ThrowsAsync<CategorizationException>(() => service.ChangeRuleCategoryAsync(1, 8));
        var noRule = await Assert.ThrowsAsync<CategorizationException>(() => service.ChangeRuleCategoryAsync(99, 5));
        var noCategory = await Assert.ThrowsAsync<CategorizationException>(() => service.ChangeRuleCategoryAsync(1, 99));
        await service.ChangeRuleCategoryAsync(1, 6);
        await service.ChangeRuleCategoryAsync(2, 7);

        Assert.Equal(CategorizationErrorCode.CategoryKindMismatch, mismatch.Code);
        Assert.Equal(CategorizationErrorCode.CategoryInactive, inactive.Code);
        Assert.Equal(CategorizationErrorCode.RuleNotFound, noRule.Code);
        Assert.Equal(CategorizationErrorCode.CategoryNotFound, noCategory.Code);
        Assert.Equal(6, expenseRule.CategoryId);
        Assert.Equal(7, transferRule.CategoryId);
    }

    [Fact]
    public async Task DeleteRule_RemovesOrReturnsFalse()
    {
        var category = _world.Categories.AddCategory(5);
        var rule = _world.Rules.AddRule(1, category, "REBUT");

        Assert.True(await _world.CategorizationService().DeleteRuleAsync(1));
        Assert.False(await _world.CategorizationService().DeleteRuleAsync(1));

        Assert.Contains(rule, _world.Rules.Removed);
        Assert.Empty(_world.Rules.Rules);
    }

    [Fact]
    public async Task GetRules_IsForwardedToQueries()
    {
        await _world.CategorizationService().GetRulesAsync();

        Assert.Equal(1, _world.RuleQueries.Calls);
    }

    [Fact]
    public void Suggest_DelegatesToThePureRule()
    {
        var category = _world.Categories.AddCategory(5);
        var rules = new List<CategoryRule> { _world.Rules.AddRule(1, category, "REBUT") };
        var transaction = _world.BankTransactions.AddTransaction(1, -10m, movement: "rebut");

        Assert.Same(category, _world.CategorizationService().Suggest(transaction, rules));
        Assert.Same(category, LedgerRules.SuggestCategory(transaction, rules));
    }
}
