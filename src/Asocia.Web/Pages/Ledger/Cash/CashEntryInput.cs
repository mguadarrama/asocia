using Asocia.Core.Ledger;

namespace Asocia.Web.Pages.Ledger.Cash;

// Datos del formulario rapido «Nuevo apunte» y de la edicion de un apunte.
// El importe viaja como texto positivo; el tipo (entrada o salida) decide
// el signo. La categoria es opcional.
public sealed class CashEntryInput
{
    public DateOnly? Date { get; set; }

    public string Description { get; set; } = "";

    public string Type { get; set; } = "in";

    public string? AmountText { get; set; }

    public int? CategoryId { get; set; }

    public bool IsOut => string.Equals(Type, "out", StringComparison.Ordinal);

    public static string KindOf(LedgerCategoryKind kind) =>
        kind == LedgerCategoryKind.Transfer ? "both" : kind == LedgerCategoryKind.Income ? "in" : "out";
}
