using Asocia.Core.Banking;
using Asocia.Core.Common;

namespace Asocia.Core.Ledger;

// Caso de uso de la clasificación de los movimientos del banco con las
// categorías propias de la asociación, y de las reglas aprendidas. Cada
// operación con escrituras abre UNA transacción con IUnitOfWork (o se une a
// la de quien llama): o se guarda el movimiento y su regla, o no se guarda
// nada. La sugerencia es una regla pura (LedgerRules.SuggestCategory) y la
// lista de reglas se reenvía a ICategoryRuleQueryService.
public sealed class CategorizationService(
    ILedgerBankTransactionRepository transactions,
    ILedgerCategoryRepository categories,
    ICategoryRuleRepository rules,
    ICategoryRuleQueryService ruleQueries,
    IUnitOfWork unitOfWork,
    TimeProvider time) : ICategorizationService
{
    public LedgerCategory? Suggest(BankTransaction transaction, IReadOnlyList<CategoryRule> rules) =>
        LedgerRules.SuggestCategory(transaction, rules);

    public Task ClassifyAsync(
        int transactionId,
        int categoryId,
        RuleScope learn,
        int reviewerId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await transactions.FindAsync(transactionId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.TransactionNotFound,
                    $"No existe el movimiento {transactionId}.");

            if (!LedgerRules.IsClassifiable(transaction))
            {
                throw new CategorizationException(
                    CategorizationErrorCode.TransactionNotClassifiable,
                    $"El movimiento {transactionId} no se puede clasificar en su estado actual.");
            }

            var category = await categories.FindAsync(categoryId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.CategoryNotFound,
                    $"No existe la categoria {categoryId}.");

            if (!category.IsActive)
            {
                throw new CategorizationException(
                    CategorizationErrorCode.CategoryInactive,
                    $"La categoria {categoryId} esta desactivada.");
            }

            var kind = LedgerRules.KindOfAmount(transaction.Amount)!.Value;
            if (!LedgerRules.Accepts(category.Kind, kind))
            {
                throw new CategorizationException(
                    CategorizationErrorCode.CategoryKindMismatch,
                    $"La categoria {categoryId} no es del tipo del movimiento {transactionId}.");
            }

            transaction.CategoryId = category.Id;
            transaction.Status = BankTransactionStatus.Categorized;
            transaction.ReviewedByMemberId = reviewerId;
            transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;

            if (learn != RuleScope.None)
            {
                await LearnAsync(transaction, category, learn, reviewerId, token);
            }

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task<int> ApplySuggestionsAsync(int reviewerId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var loaded = await rules.ListWithCategoryUntrackedAsync(token);
            var pending = await transactions.ListPendingCategorizationAsync(token);

            var count = 0;
            var now = time.GetUtcNow().UtcDateTime;
            foreach (var transaction in pending)
            {
                var category = LedgerRules.SuggestCategory(transaction, loaded);
                if (category is null)
                {
                    continue;
                }

                transaction.CategoryId = category.Id;
                transaction.Status = BankTransactionStatus.Categorized;
                transaction.ReviewedByMemberId = reviewerId;
                transaction.ReviewedAtUtc = now;
                count++;
            }

            await unitOfWork.SaveChangesAsync(token);
            return count;
        }, ct);

    public Task UnclassifyAsync(int transactionId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await transactions.FindAsync(transactionId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.TransactionNotFound,
                    $"No existe el movimiento {transactionId}.");

            // Doble envio de «Quitar»: ya no tiene categoria, no hay nada que
            // deshacer y no es un error.
            if (transaction.CategoryId is null)
            {
                return true;
            }

            transaction.CategoryId = null;
            if (transaction.Amount < 0)
            {
                transaction.Status = BankTransactionStatus.Unreviewed;
                transaction.ReviewedByMemberId = null;
                transaction.ReviewedAtUtc = null;
            }
            else
            {
                // El ingreso vuelve a «No es cuota»: es el estado del que
                // salio al clasificarlo.
                transaction.Status = BankTransactionStatus.NotAFee;
            }

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task<IReadOnlyList<CategoryRuleRow>> GetRulesAsync(CancellationToken ct = default) =>
        ruleQueries.GetRulesAsync(ct);

    public Task ChangeRuleCategoryAsync(
        int ruleId, int categoryId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var rule = await rules.FindWithCategoryAsync(ruleId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.RuleNotFound,
                    $"No existe la regla {ruleId}.");

            var category = await categories.FindAsync(categoryId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.CategoryNotFound,
                    $"No existe la categoria {categoryId}.");

            if (!LedgerRules.CanRuleMoveTo(rule.Category?.Kind, category.Kind))
            {
                throw new CategorizationException(
                    CategorizationErrorCode.CategoryKindMismatch,
                    $"La categoria {categoryId} no es del tipo de la regla {ruleId}.");
            }

            if (!category.IsActive)
            {
                throw new CategorizationException(
                    CategorizationErrorCode.CategoryInactive,
                    $"La categoria {categoryId} esta desactivada.");
            }

            rule.CategoryId = category.Id;
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task<bool> DeleteRuleAsync(int ruleId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var rule = await rules.FindAsync(ruleId, token);
            if (rule is null)
            {
                return false;
            }

            rules.Remove(rule);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

    private async Task LearnAsync(
        BankTransaction transaction,
        LedgerCategory category,
        RuleScope learn,
        int reviewerId,
        CancellationToken ct)
    {
        var movementKey = CategoryRuleKeys.Movement(transaction);
        if (movementKey.Length == 0)
        {
            // Sin Moviment no hay texto con el que reconocer el movimiento la
            // proxima vez: no se aprende una regla que valdria para todo.
            return;
        }

        // Moviment + Mes dades con Mes dades vacio no distingue nada de
        // «solo Moviment»: se guarda como regla de Moviment.
        var detailsKey = learn == RuleScope.MovementAndDetails
            ? CategoryRuleKeys.Details(transaction)
            : null;

        var existing = await rules.FindByKeysAsync(movementKey, detailsKey, ct);
        if (existing is not null)
        {
            // La regla ya existia: se queda con la categoria nueva.
            existing.CategoryId = category.Id;
            return;
        }

        rules.Add(new CategoryRule
        {
            CategoryId = category.Id,
            MovementKey = movementKey,
            DetailsKey = detailsKey,
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
            CreatedByMemberId = reviewerId,
        });
    }

    private async Task<T> TransactAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var result = await work(ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
