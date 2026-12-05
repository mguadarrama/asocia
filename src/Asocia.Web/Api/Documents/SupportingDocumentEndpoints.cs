using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Settings;
using Asocia.Web.Api.Ledger;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Asocia.Web.Api.Documents;

// Justificantes de gastos e ingresos. Leer y descargar pide TreasuryRead;
// subir, vincular, desvincular y borrar, Treasury. Los errores llevan codigo
// documents.* y las descargas van con cabeceras que impiden ejecutar nada.
public static class SupportingDocumentEndpoints
{
    // Margen para el resto del formulario (importe, fecha, notas...) sobre el
    // maximo del fichero.
    private const long FormOverheadBytes = 1024 * 1024;

    public static RouteGroupBuilder MapSupportingDocumentsApi(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/documents");
        group.RequireAuthorization(Policies.TreasuryRead);
        group.WithTags("Documents");
        group.WithApiExceptionTranslator<SupportingDocumentExceptionTranslator>();

        group.MapGet("", ListAsync)
            .WithName("DocumentsList")
            .Produces<SupportingDocumentListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/pending", ListPendingAsync)
            .WithName("DocumentsListPending")
            .Produces<SupportingDocumentListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        group.MapGet("/{id:int}", GetAsync)
            .WithName("DocumentsGet")
            .Produces<SupportingDocumentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:int}/file", DownloadAsync)
            .WithName("DocumentsDownload")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:int}/proposals", ProposalsAsync)
            .WithName("DocumentsProposals")
            .Produces<SupportingDocumentProposalListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("", UploadAsync)
            .RequireAuthorization(Policies.Treasury)
            .Accepts<SupportingDocumentUploadForm>("multipart/form-data")
            .DisableAntiforgery()
            .WithName("DocumentsUpload")
            .Produces<SupportingDocumentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        group.MapPost("/{id:int}/bank-transaction", LinkBankTransactionAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("DocumentsLinkBankTransaction")
            .Produces<SupportingDocumentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:int}/cash-entry", LinkCashEntryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("DocumentsLinkCashEntry")
            .Produces<SupportingDocumentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:int}/unlink", UnlinkAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("DocumentsUnlink")
            .Produces<SupportingDocumentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:int}", DeleteAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("DocumentsDelete")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> ListAsync(
        int? bankTransactionId,
        int? cashEntryId,
        ISupportingDocumentService documents,
        CancellationToken ct)
    {
        if (bankTransactionId is not null && cashEntryId is not null)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["cashEntryId"] = ["one_target_only"],
            });
        }

        if (bankTransactionId is { } transactionId)
        {
            var rows = await documents.ListForBankTransactionAsync(transactionId, ct);
            return Results.Ok(ToResponse(rows));
        }

        if (cashEntryId is { } entryId)
        {
            var rows = await documents.ListForCashEntryAsync(entryId, ct);
            return Results.Ok(ToResponse(rows));
        }

        var pending = await documents.ListPendingAsync(ct);
        return Results.Ok(ToResponse(pending));
    }

    private static async Task<IResult> ListPendingAsync(
        ISupportingDocumentService documents, CancellationToken ct)
    {
        var rows = await documents.ListPendingAsync(ct);
        return Results.Ok(ToResponse(rows));
    }

    private static async Task<IResult> GetAsync(
        int id, ISupportingDocumentService documents, CancellationToken ct)
    {
        var item = await documents.GetAsync(id, ct);
        return item is null
            ? ApiResults.NotFound(SupportingDocumentErrorCodes.NotFound)
            : Results.Ok(item.ToResponse());
    }

    private static async Task<IResult> ProposalsAsync(
        int id, ISupportingDocumentService documents, CancellationToken ct)
    {
        var proposals = await documents.ProposeAsync(id, ct);
        return Results.Ok(new SupportingDocumentProposalListResponse(
            [.. proposals.Select(proposal => proposal.ToResponse())]));
    }

    private static async Task<IResult> DownloadAsync(
        int id,
        ISupportingDocumentService documents,
        HttpContext http,
        CancellationToken ct)
    {
        var content = await documents.OpenAsync(id, ct);
        if (content is null)
        {
            return ApiResults.NotFound(SupportingDocumentErrorCodes.FileMissing);
        }

        var document = content.Document;
        var inline = SupportingDocumentFile.IsInline(document.ContentType);
        var disposition = new ContentDispositionHeaderValue(inline ? "inline" : "attachment");
        disposition.SetHttpFileName(document.OriginalFileName);

        http.Response.Headers.ContentDisposition = disposition.ToString();
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        http.Response.Headers.ContentSecurityPolicy =
            "default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'; sandbox";
        http.Response.Headers.CacheControl = "private, no-store";

        return Results.File(
            content.Content,
            document.ContentType,
            enableRangeProcessing: false);
    }

    private static async Task<IResult> UploadAsync(
        HttpContext http,
        ISupportingDocumentService documents,
        IOptions<SupportingDocumentOptions> options,
        ICurrentMember current,
        CancellationToken ct)
    {
        var maxBytes = Math.Max(1, options.Value.MaxBytes);
        var requestLimit = maxBytes + FormOverheadBytes;

        // El corte ocurre antes de construir el formulario: una peticion
        // enorme no se llega a leer entera.
        var feature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = requestLimit;
        }

        if (http.Request.ContentLength > requestLimit)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge,
                SupportingDocumentErrorCodes.RequestTooLarge);
        }

        if (!http.Request.HasFormContentType)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["file"] = ["required"],
            });
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(ct);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge,
                SupportingDocumentErrorCodes.RequestTooLarge);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.RequestInvalid);
        }

        var file = form.Files.GetFile("file");
        var errors = new Dictionary<string, string[]>();

        if (file is null || file.Length == 0)
        {
            LedgerValidation.Add(errors, "file", "required");
        }
        else if (file.Length > maxBytes)
        {
            LedgerValidation.Add(errors, "file", "too_large");
        }

        var amount = ParseAmount(form["amount"], errors);
        var date = ParseDate(form["date"], errors);
        var bankTransactionId = ParseId(form["bankTransactionId"], errors);
        var cashEntryId = ParseId(form["cashEntryId"], errors);

        if (bankTransactionId is not null && cashEntryId is not null)
        {
            LedgerValidation.Add(errors, "cashEntryId", "one_target_only");
        }

        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        using var memory = new MemoryStream();
        await file!.CopyToAsync(memory, ct);
        memory.Position = 0;

        var created = await documents.UploadAsync(
            new SupportingDocumentUpload(
                file.FileName,
                memory,
                file.Length,
                amount,
                date,
                CleanNotes(form["notes"]),
                reviewer.Value,
                SupportingDocumentSource.Manual,
                bankTransactionId,
                cashEntryId),
            ct);

        return Results.Created($"/api/v1/documents/{created.Id}", created.ToResponse());
    }

    private static async Task<IResult> LinkBankTransactionAsync(
        int id,
        LinkBankTransactionRequest request,
        ISupportingDocumentService documents,
        CancellationToken ct)
    {
        if (request.BankTransactionId is not > 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["bankTransactionId"] = ["required"],
            });
        }

        var updated = await documents.LinkToBankTransactionAsync(
            id, request.BankTransactionId.Value, ct);
        return Results.Ok(updated.ToResponse());
    }

    private static async Task<IResult> LinkCashEntryAsync(
        int id,
        LinkCashEntryRequest request,
        ISupportingDocumentService documents,
        CancellationToken ct)
    {
        if (request.CashEntryId is not > 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["cashEntryId"] = ["required"],
            });
        }

        var updated = await documents.LinkToCashEntryAsync(id, request.CashEntryId.Value, ct);
        return Results.Ok(updated.ToResponse());
    }

    private static async Task<IResult> UnlinkAsync(
        int id, ISupportingDocumentService documents, CancellationToken ct)
    {
        var updated = await documents.UnlinkAsync(id, ct);
        return Results.Ok(updated.ToResponse());
    }

    private static async Task<IResult> DeleteAsync(
        int id, ISupportingDocumentService documents, CancellationToken ct)
    {
        await documents.DeleteAsync(id, ct);
        return Results.NoContent();
    }

    private static SupportingDocumentListResponse ToResponse(
        IReadOnlyList<SupportingDocumentItem> items) =>
        new([.. items.Select(item => item.ToResponse())]);

    private static decimal? ParseAmount(string? text, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!decimal.TryParse(
            text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            LedgerValidation.Add(errors, "amount", "invalid");
            return null;
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            LedgerValidation.Add(errors, "amount", "money");
            return null;
        }

        return amount;
    }

    private static DateOnly? ParseDate(string? text, Dictionary<string, string[]> errors)
    {
        if (!LedgerValidation.TryParseDate(text, out var date))
        {
            LedgerValidation.Add(errors, "date", "invalid_date");
            return null;
        }

        return date;
    }

    private static int? ParseId(string? text, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (!int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            || id <= 0)
        {
            LedgerValidation.Add(errors, "id", "invalid");
            return null;
        }

        return id;
    }

    private static string? CleanNotes(string? notes)
    {
        var clean = (notes ?? "").Trim();
        return clean.Length == 0 ? null : clean;
    }
}
