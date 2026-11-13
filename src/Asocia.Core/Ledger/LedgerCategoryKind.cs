namespace Asocia.Core.Ledger;

// Tipo de una categoria del libro de caja: los gastos (importes negativos)
// y los ingresos (importes positivos) se clasifican por separado para que
// una categoria nunca se aplique al tipo equivocado.
public enum LedgerCategoryKind
{
    Expense,
    Income,
}
