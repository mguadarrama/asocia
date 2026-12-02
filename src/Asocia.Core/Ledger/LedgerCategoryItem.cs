namespace Asocia.Core.Ledger;

// Categoria tal como la muestran las pantallas: un record de lectura, sin
// entidad de EF ni seguimiento. La usan caja, reglas y el propio listado de
// categorias.
public sealed record LedgerCategoryItem(
    int Id,
    string Name,
    LedgerCategoryKind Kind,
    int SortOrder,
    bool IsActive)
{
    public static LedgerCategoryItem From(LedgerCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return new LedgerCategoryItem(
            category.Id, category.Name, category.Kind, category.SortOrder, category.IsActive);
    }
}
