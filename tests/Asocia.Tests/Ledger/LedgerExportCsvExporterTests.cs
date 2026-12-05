using System.Text;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger;

// Formato del CSV para la gestoria: UTF-8 con BOM, separador `;`, fechas
// dd/MM/yyyy e importes con coma decimal y sin separador de miles. Las
// cabeceras y los valores sinteticos llegan ya traducidos.
public sealed class LedgerExportCsvExporterTests
{
    private static readonly LedgerExportMovementHeaders Headers = new(
        "Fecha",
        "Tipo de cuenta",
        "Cuenta",
        "Concepto",
        "Importe",
        "Tipo",
        "Categoría",
        "Nº de socio",
        "Socio",
        "NIF",
        "Estado",
        "Referencia del cobro",
        "Justificante");

    private static readonly LedgerExportSummaryHeaders SummaryHeaders =
        new("Categoría", "Tipo", "Importe");

    private static readonly LedgerExportLabels Labels = new(
        "Banco", "Caja", "Ingreso", "Gasto", "Clasificado", "Sin clasificar",
        "Cuotas de socios", "Traspaso", "Sí", "No");

    [Fact]
    public void ExportMovements_StartsWithBomAndUsesFormatForExcelSpain()
    {
        var row = new LedgerExportMovement(
            new DateOnly(2027, 3, 5),
            LedgerExportAccountKind.Bank,
            "Cuenta principal",
            "Luz; agua",
            1234.56m,
            LedgerExportDirection.Income,
            "Suministros",
            false,
            null,
            null,
            null,
            true,
            null);

        var bytes = LedgerExportCsvExporter.ExportMovements([row], Headers, Labels);

        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var lines = Lines(bytes);
        Assert.Equal(
            "Fecha;Tipo de cuenta;Cuenta;Concepto;Importe;Tipo;Categoría;Nº de socio;Socio;NIF;Estado;Referencia del cobro;Justificante",
            lines[0]);
        Assert.Equal(
            "05/03/2027;Banco;Cuenta principal;\"Luz; agua\";1234,56;Ingreso;Suministros;;;;Clasificado;;No",
            lines[1]);
    }

    [Fact]
    public void ExportMovements_ExpenseAmountKeepsTheMinusAndIsNotEscaped()
    {
        var row = new LedgerExportMovement(
            new DateOnly(2027, 2, 10),
            LedgerExportAccountKind.Cash,
            "Caja",
            "Compra de material",
            -1234.5m,
            LedgerExportDirection.Expense,
            null,
            false,
            null,
            null,
            null,
            false,
            null);

        var line = Lines(LedgerExportCsvExporter.ExportMovements([row], Headers, Labels))[1];

        // Excel tiene que poder sumarlo: es -1234,50, no un texto.
        Assert.Contains(";-1234,50;", line);
        Assert.DoesNotContain("'-1234", line);
        Assert.Contains(";Sin clasificar;", line);
    }

    [Fact]
    public void ExportMovements_ShowsSupportingFileName()
    {
        var row = new LedgerExportMovement(
            new DateOnly(2027, 3, 5),
            LedgerExportAccountKind.Bank,
            "Cuenta principal",
            "Ferreteria",
            -42.50m,
            LedgerExportDirection.Expense,
            null,
            false,
            null,
            null,
            null,
            true,
            null,
            "factura-123.pdf");

        var line = Lines(LedgerExportCsvExporter.ExportMovements([row], Headers, Labels))[1];

        Assert.EndsWith(";factura-123.pdf", line);
    }

    [Fact]
    public void ExportSummary_TranslatesSyntheticCategories()
    {
        var rows = new List<LedgerExportSummaryLine>
        {
            new(LedgerExportCategoryKind.MemberFees, null, LedgerExportSummaryKind.Income, 60m),
            new(LedgerExportCategoryKind.Unclassified, null, LedgerExportSummaryKind.Expense, 20m),
            new(LedgerExportCategoryKind.Category, "Luz", LedgerExportSummaryKind.Expense, 5m),
        };

        var lines = Lines(
            LedgerExportCsvExporter.ExportSummary(rows, SummaryHeaders, Labels));

        Assert.Equal("Categoría;Tipo;Importe", lines[0]);
        Assert.Contains("Cuotas de socios;Ingreso;60,00", lines);
        Assert.Contains("Sin clasificar;Gasto;20,00", lines);
        Assert.Contains("Luz;Gasto;5,00", lines);
    }

    private static string[] Lines(byte[] bytes) =>
        Encoding.UTF8.GetString(bytes[3..])
            .ReplaceLineEndings("\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
