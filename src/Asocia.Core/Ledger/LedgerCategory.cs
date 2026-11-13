namespace Asocia.Core.Ledger;

// Categoria propia de cada asociacion (Banca, Agua, Seguros...). No hay
// ninguna escrita en el codigo: las crea el tesorero.
public sealed class LedgerCategory
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public LedgerCategoryKind Kind { get; set; }

    public bool IsActive { get; set; } = true;

    // Orden en el que se muestran las categorias en los desplegables.
    public int SortOrder { get; set; }

    public ICollection<CategoryRule> Rules { get; set; } = [];
}
