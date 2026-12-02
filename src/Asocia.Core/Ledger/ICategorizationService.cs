using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

// Una regla aprendida tal como la muestra la pagina Rules, sin entidad de
// EF: la categoria actual y las que puede elegir.
public sealed record CategoryRuleItem(
    int Id,
    string MovementKey,
    string? DetailsKey,
    int CategoryId,
    LedgerCategoryItem? Category);

// Una fila de Rules: la regla y las categorias compatibles con su tipo.
public sealed record CategoryRuleRow(
    CategoryRuleItem Rule,
    IReadOnlyList<LedgerCategoryItem> Categories);

public interface ICategorizationService
{
    // Funcion pura sobre las reglas ya cargadas (con su Category). Devuelve
    // la categoria sugerida o null. Prioridad: una regla de Moviment +
    // Mes dades gana a una que solo mira Moviment. La categoria tiene que
    // estar activa y ser del tipo del importe (gasto si es negativo,
    // ingreso si es positivo, o traspaso para los dos signos).
    LedgerCategory? Suggest(BankTransaction transaction, IReadOnlyList<CategoryRule> rules);

    // Clasifica un movimiento y, si learn no es None, aprende o actualiza
    // la regla. Todo en una sola transaccion.
    Task ClassifyAsync(
        int transactionId,
        int categoryId,
        RuleScope learn,
        int reviewerId,
        CancellationToken ct = default);

    // Clasifica de golpe todos los pendientes con sugerencia. Devuelve
    // cuantos ha clasificado.
    Task<int> ApplySuggestionsAsync(int reviewerId, CancellationToken ct = default);

    // Quita la categoria y devuelve el movimiento a su estado anterior:
    // Unreviewed si es un gasto, NotAFee si es un ingreso. No borra la regla.
    Task UnclassifyAsync(int transactionId, CancellationToken ct = default);

    // Reglas aprendidas por movimiento y concepto, con las categorias
    // activas compatibles con el tipo de cada una. Orden: movimiento y
    // concepto.
    Task<IReadOnlyList<CategoryRuleRow>> GetRulesAsync(CancellationToken ct = default);

    // Cambia la categoria de una regla. Una regla de gastos no puede
    // apuntar a una categoria de ingresos (ni al reves); las de traspaso
    // valen para los dos signos y pueden pasar a gasto o a ingreso.
    // RuleNotFound, CategoryNotFound, CategoryKindMismatch, CategoryInactive.
    Task ChangeRuleCategoryAsync(
        int ruleId, int categoryId, CancellationToken ct = default);

    // Borra una regla. Devuelve false si ya no existe.
    Task<bool> DeleteRuleAsync(int ruleId, CancellationToken ct = default);
}
