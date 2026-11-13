using Asocia.Core.Ledger;

namespace Asocia.Web.Pages.Ledger.Categories;

// Datos de alta y edicion de una categoria. El nombre es unico y de 100
// caracteres como maximo; el tipo no cambia despues de crear la categoria
// (cambiarlo dejaria reglas y movimientos con el tipo equivocado).
public sealed class CategoryInput
{
    public string Name { get; set; } = "";

    public LedgerCategoryKind Kind { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}
