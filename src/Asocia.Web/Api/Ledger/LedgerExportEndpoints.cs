using System.Globalization;
using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Api.Ledger;

// GET /api/v1/ledger/export y /api/v1/ledger/export/summary: los dos CSV que
// se mandan a la gestoria (libro diario y totales por categoria). Validan la
// forma del rango, comprueban la politica y llaman a ILedgerExportService.
// Las cabeceras y los valores sinteticos salen en el idioma de la peticion:
// RequestLocalization ya ha aplicado `?culture=` al llegar aqui.
internal static class LedgerExportEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var export = api.MapGroup("/ledger/export")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Ledger");

        export.MapGet("", ExportMovementsAsync)
            .WithName("LedgerExport")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        export.MapGet("/summary", ExportSummaryAsync)
            .WithName("LedgerExportSummary")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> ExportMovementsAsync(
        string? from,
        string? to,
        string? culture,
        ILedgerExportService service,
        IStringLocalizer<LedgerText> text,
        CancellationToken ct)
    {
        _ = culture;
        var (fromDate, toDate, errors) = ParseRange(from, to);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var result = await service.BuildAsync(fromDate!.Value, toDate!.Value, ct);
        var bytes = LedgerExportCsvExporter.ExportMovements(
            result.Movements, MovementHeaders(text), Labels(text));

        return Results.File(
            bytes,
            "text/csv; charset=utf-8",
            FileName("contabilidad", result));
    }

    private static async Task<IResult> ExportSummaryAsync(
        string? from,
        string? to,
        string? culture,
        ILedgerExportService service,
        IStringLocalizer<LedgerText> text,
        CancellationToken ct)
    {
        _ = culture;
        var (fromDate, toDate, errors) = ParseRange(from, to);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var result = await service.BuildAsync(fromDate!.Value, toDate!.Value, ct);
        var bytes = LedgerExportCsvExporter.ExportSummary(
            result.Summary, SummaryHeaders(text), Labels(text));

        return Results.File(
            bytes,
            "text/csv; charset=utf-8",
            FileName("contabilidad-resumen", result));
    }

    // Las dos fechas son obligatorias y van en "yyyy-MM-dd". Un rango al reves
    // o de mas de dos anos lo rechaza el servicio con su codigo.
    private static (DateOnly? From, DateOnly? To, Dictionary<string, string[]> Errors)
        ParseRange(string? from, string? to)
    {
        var errors = new Dictionary<string, string[]>();
        DateOnly? fromDate = null;
        DateOnly? toDate = null;

        if (string.IsNullOrWhiteSpace(from))
        {
            LedgerValidation.Add(errors, "from", "required");
        }
        else if (LedgerValidation.TryParseDate(from, out var parsedFrom))
        {
            fromDate = parsedFrom;
        }
        else
        {
            LedgerValidation.Add(errors, "from", "invalid_date");
        }

        if (string.IsNullOrWhiteSpace(to))
        {
            LedgerValidation.Add(errors, "to", "required");
        }
        else if (LedgerValidation.TryParseDate(to, out var parsedTo))
        {
            toDate = parsedTo;
        }
        else
        {
            LedgerValidation.Add(errors, "to", "invalid_date");
        }

        return (fromDate, toDate, errors);
    }

    private static string FileName(string prefix, LedgerExportResult result) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{prefix}-{result.From:yyyy-MM-dd}-{result.To:yyyy-MM-dd}.csv");

    private static LedgerExportMovementHeaders MovementHeaders(
        IStringLocalizer<LedgerText> text) =>
        new(
            text["Export_Header_Date"],
            text["Export_Header_AccountKind"],
            text["Export_Header_Account"],
            text["Export_Header_Concept"],
            text["Export_Header_Amount"],
            text["Export_Header_Direction"],
            text["Export_Header_Category"],
            text["Export_Header_MemberNumber"],
            text["Export_Header_MemberName"],
            text["Export_Header_NationalId"],
            text["Export_Header_Status"],
            text["Export_Header_FeeReference"],
            text["Export_Header_SupportingDocument"]);

    private static LedgerExportSummaryHeaders SummaryHeaders(
        IStringLocalizer<LedgerText> text) =>
        new(
            text["Export_Summary_Header_Category"],
            text["Export_Summary_Header_Kind"],
            text["Export_Summary_Header_Amount"]);

    private static LedgerExportLabels Labels(IStringLocalizer<LedgerText> text) =>
        new(
            text["Export_Value_Bank"],
            text["Export_Value_Cash"],
            text["Export_Value_Income"],
            text["Export_Value_Expense"],
            text["Export_Value_Classified"],
            text["Export_Value_Unclassified"],
            text["Export_Value_MemberFees"],
            text["Export_Value_Transfer"],
            text["Export_Value_SupportingDocumentYes"],
            text["Export_Value_SupportingDocumentNo"]);
}
