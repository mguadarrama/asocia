namespace Asocia.Core.Ledger;

// Tipo de una categoria del libro de caja: los gastos (importes negativos)
// y los ingresos (importes positivos) se clasifican por separado para que
// una categoria nunca se aplique al tipo equivocado. Los traspasos
// (ingresar efectivo en el banco o sacarlo) valen para los dos signos y no
// cuentan como ingreso ni como gasto en los informes.
public enum LedgerCategoryKind
{
    Expense,
    Income,
    Transfer,
}
