using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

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
}
