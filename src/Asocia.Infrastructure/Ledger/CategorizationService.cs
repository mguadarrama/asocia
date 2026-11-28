using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Sugiere, clasifica y deshace movimientos del banco con las categorias
// propias de la asociacion. Cada operacion con escrituras abre UNA
// transaccion: o se guarda el movimiento y su regla, o no se guarda nada.
public sealed class CategorizationService(AsociaDbContext db, TimeProvider time) : ICategorizationService
{
    public LedgerCategory? Suggest(BankTransaction transaction, IReadOnlyList<CategoryRule> rules)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(rules);

        var kind = KindOf(transaction);
        if (kind is null)
        {
            return null;
        }

        var movementKey = CategoryRuleKeys.Movement(transaction);
        var detailsKey = CategoryRuleKeys.Details(transaction);

        // Orden estable por Id: si hubiera dos reglas equivalentes, manda la
        // primera aprendida.
        var ordered = rules.OrderBy(r => r.Id);

        // Primero la regla mas concreta: Moviment y Mes dades.
        if (detailsKey is not null)
        {
            var both = ordered.FirstOrDefault(r =>
                r.DetailsKey is not null
                && string.Equals(r.MovementKey, movementKey, StringComparison.Ordinal)
                && string.Equals(r.DetailsKey, detailsKey, StringComparison.Ordinal)
                && Applies(r, kind.Value));
            if (both is not null)
            {
                return both.Category;
            }
        }

        // Si no, la que solo mira Moviment (DetailsKey null).
        var movementOnly = ordered.FirstOrDefault(r =>
            r.DetailsKey is null
            && string.Equals(r.MovementKey, movementKey, StringComparison.Ordinal)
            && Applies(r, kind.Value));
        return movementOnly?.Category;
    }

    public Task ClassifyAsync(
        int transactionId,
        int categoryId,
        RuleScope learn,
        int reviewerId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await db.BankTransactions
                .FirstOrDefaultAsync(t => t.Id == transactionId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.TransactionNotFound,
                    $"No existe el movimiento {transactionId}.");

            if (!IsClassifiable(transaction))
            {
                throw new CategorizationException(
                    CategorizationErrorCode.TransactionNotClassifiable,
                    $"El movimiento {transactionId} no se puede clasificar en su estado actual.");
            }

            var category = await db.LedgerCategories
                .FirstOrDefaultAsync(c => c.Id == categoryId, token)
                ?? throw new CategorizationException(
                    CategorizationErrorCode.CategoryNotFound,
                    $"No existe la categoria {categoryId}.");

            if (!category.IsActive)
            {
                throw new CategorizationException(
                    CategorizationErrorCode.CategoryInactive,
                    $"La categoria {categoryId} esta desactivada.");
            }

            var kind = KindOf(transaction)!.Value;
            if (!Accepts(category.Kind, kind))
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

            await db.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task<int> ApplySuggestionsAsync(int reviewerId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var rules = await db.CategoryRules
                .Include(r => r.Category)
                .AsNoTracking()
                .ToListAsync(token);

            var pending = await db.BankTransactions
                .Where(t => (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
                    || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee))
                .ToListAsync(token);

            var count = 0;
            var now = time.GetUtcNow().UtcDateTime;
            foreach (var transaction in pending)
            {
                var category = Suggest(transaction, rules);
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

            await db.SaveChangesAsync(token);
            return count;
        }, ct);

    public Task UnclassifyAsync(int transactionId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await db.BankTransactions
                .FirstOrDefaultAsync(t => t.Id == transactionId, token)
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

            await db.SaveChangesAsync(token);
            return true;
        }, ct);

    // Gastos: pendientes de revisar o ya clasificados (para cambiar la
    // categoria). Ingresos: marcados como «No es cuota» o ya clasificados.
    // Los ingresos sin revisar siguen en Revisar ingresos; los Matched y los
    // Ignored no se clasifican aqui.
    private static bool IsClassifiable(BankTransaction transaction) =>
        transaction.Amount != 0
        && (transaction.Amount < 0
            ? transaction.Status is BankTransactionStatus.Unreviewed or BankTransactionStatus.Categorized
            : transaction.Status is BankTransactionStatus.NotAFee or BankTransactionStatus.Categorized);

    private static LedgerCategoryKind? KindOf(BankTransaction transaction) =>
        transaction.Amount < 0 ? LedgerCategoryKind.Expense
        : transaction.Amount > 0 ? LedgerCategoryKind.Income
        : null;

    private static bool Applies(CategoryRule rule, LedgerCategoryKind kind) =>
        rule.Category is { IsActive: true } category && Accepts(category.Kind, kind);

    // Las categorias de traspaso sirven para los dos signos (ingresar
    // efectivo en el banco o sacarlo); el resto solo para el suyo.
    private static bool Accepts(LedgerCategoryKind categoryKind, LedgerCategoryKind kind) =>
        categoryKind == kind || categoryKind == LedgerCategoryKind.Transfer;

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

        var existing = await db.CategoryRules
            .FirstOrDefaultAsync(r =>
                r.MovementKey == movementKey && r.DetailsKey == detailsKey, ct);

        if (existing is not null)
        {
            // La regla ya existia: se queda con la categoria nueva.
            existing.CategoryId = category.Id;
            return;
        }

        db.CategoryRules.Add(new CategoryRule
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
        if (db.Database.CurrentTransaction is not null)
        {
            return await work(ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work(ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
