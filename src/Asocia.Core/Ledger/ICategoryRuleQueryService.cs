namespace Asocia.Core.Ledger;

// Lecturas de las reglas aprendidas (adaptador de lectura en
// Infrastructure). El caso de uso CategorizationService las reenvía tal cual.
public interface ICategoryRuleQueryService
{
    // Reglas por movimiento y concepto, con las categorías activas
    // compatibles con el tipo de cada una.
    Task<IReadOnlyList<CategoryRuleRow>> GetRulesAsync(CancellationToken ct = default);
}
