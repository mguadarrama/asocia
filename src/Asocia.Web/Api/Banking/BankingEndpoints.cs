using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Asocia.Web.Api.Banking;

// Endpoints de cuentas, extractos, movimientos y Revisar ingresos. Validan
// la forma de la entrada, comprueban la politica y llaman a los servicios de
// Core/Banking. Nada de reglas de negocio aqui y ningun endpoint para borrar
// movimientos.
public static class BankingEndpoints
{
    // Mismos límites que Pages/Banking/Import.
    private const long MaxStatementBytes = 5 * 1024 * 1024;

    // La petición entera (multipart) se corta antes de leerla: el fichero
    // tiene 5 MiB y el resto del formulario necesita margen. Antes esto era
    // el [RequestSizeLimit(8 MiB)] de la página.
    private const long MaxStatementRequestBytes = 8 * 1024 * 1024;

    private static readonly string[] AllowedStatementExtensions = [".xls", ".xlsx", ".csv"];

    // La tabla de movimientos muestra 100 por página (IndexModel.PageSize).
    private const int MovementPageSize = 100;

    public static RouteGroupBuilder MapBankingApi(this RouteGroupBuilder api)
    {
        api.WithApiExceptionTranslator<BankingExceptionTranslator>();

        MapAccounts(api);
        MapStatements(api);
        MapMovements(api);
        MapReconciliation(api);

        return api;
    }

    private static void MapAccounts(RouteGroupBuilder api)
    {
        var accounts = api.MapGroup("/bank-accounts")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Banking");

        accounts.MapGet("", ListAccountsAsync)
            .WithName("BankingAccountsList")
            .Produces<BankAccountListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        accounts.MapGet("/{id:int}", GetAccountAsync)
            .WithName("BankingAccountsGet")
            .Produces<BankAccountDetailsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        accounts.MapPut("/{id:int}", RenameAccountAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("BankingAccountsRename")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapStatements(RouteGroupBuilder api)
    {
        var statements = api.MapGroup("/bank-statements")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Banking");

        statements.MapGet("", ListStatementsAsync)
            .WithName("BankingStatementsList")
            .Produces<BankStatementImportListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        statements.MapPost("", ImportStatementAsync)
            .RequireAuthorization(Policies.Treasury)
            // La petición entera no puede pasar de 8 MiB, y el corte ocurre
            // antes de leer el formulario. El grupo ya valida el token con
            // ApiAntiforgeryFilter; la API no monta UseAntiforgery.
            .WithMetadata(new RequestSizeLimitAttribute(MaxStatementRequestBytes))
            .Accepts<BankStatementImportRequest>("multipart/form-data")
            .DisableAntiforgery()
            .WithName("BankingStatementsImport")
            .WithTags("Banking")
            .Produces<BankStatementImportResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);
    }

    private static void MapMovements(RouteGroupBuilder api)
    {
        api.MapGet("/bank-movements", ListMovementsAsync)
            .RequireAuthorization(Policies.TreasuryRead)
            .WithName("BankingMovementsList")
            .WithTags("Banking")
            .Produces<BankMovementListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static void MapReconciliation(RouteGroupBuilder api)
    {
        var reconciliation = api.MapGroup("/reconciliation")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Banking");

        reconciliation.MapGet("", GetReconciliationAsync)
            .WithName("BankingReconciliationList")
            .Produces<ReconcileListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        reconciliation.MapPost("/confirm-all", ConfirmAllAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("BankingReconciliationConfirmAll")
            .Produces<ReconcileBulkConfirmResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        reconciliation.MapGet("/{transactionId:int}/done", GetDoneAsync)
            .WithName("BankingReconciliationDone")
            .Produces<ReconcileDoneResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        reconciliation.MapGet("/{transactionId:int}/members", SearchMembersAsync)
            .WithName("BankingReconciliationMembers")
            .Produces<ReconcileMemberSearchResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        reconciliation.MapPost("/{transactionId:int}/confirm", ConfirmAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("BankingReconciliationConfirm")
            .Produces<ReconcileDoneResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        reconciliation.MapPost("/{transactionId:int}/not-a-fee", MarkNotAFeeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("BankingReconciliationNotAFee")
            .Produces<ReconcileDoneResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        reconciliation.MapPost("/{transactionId:int}/ignore", IgnoreAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("BankingReconciliationIgnore")
            .Produces<ReconcileDoneResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        reconciliation.MapPost("/{transactionId:int}/undo", UndoAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("BankingReconciliationUndo")
            .Produces<ReconcileDoneResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    // --- Cuentas ----------------------------------------------------------

    private static async Task<IResult> ListAccountsAsync(
        IBankAccountService accounts, CancellationToken ct)
    {
        var list = await accounts.ListAsync(ct);
        return Results.Ok(new BankAccountListResponse(
            [.. list.Select(BankingMapping.ToResponse)]));
    }

    private static async Task<IResult> GetAccountAsync(
        int id, IBankAccountService accounts, CancellationToken ct)
    {
        var account = await accounts.GetAsync(id, ct);
        return account is null
            ? ApiResults.NotFound(BankingErrorCodes.AccountNotFound)
            : Results.Ok(account.ToResponse());
    }

    private static async Task<IResult> RenameAccountAsync(
        int id,
        BankAccountRenameRequest request,
        IBankAccountService accounts,
        CancellationToken ct)
    {
        var errors = BankingValidation.ValidateRename(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        await accounts.RenameAsync(
            new BankAccountRenameCommand(id, request.DisplayName), ct);
        return Results.NoContent();
    }

    // --- Extractos --------------------------------------------------------

    private static async Task<IResult> ListStatementsAsync(
        IBankStatementImporter importer, CancellationToken ct)
    {
        var rows = await importer.ListImportsAsync(ct);
        return Results.Ok(new BankStatementImportListResponse(
            [.. rows.Select(row => new BankStatementImportRowResponse(
                row.ImportedAtUtc,
                row.FileName,
                row.ImportedBy,
                row.Account,
                row.TotalRows,
                row.NewRows,
                row.DuplicateRows,
                row.SkippedBeforeDate,
                row.SkippedAfterDate))]));
    }

    private static async Task<IResult> ImportStatementAsync(
        HttpRequest http,
        IBankStatementImporter importer,
        ICurrentMember current,
        CancellationToken ct)
    {
        // El cuerpo se mira antes de leerlo: así una petición enorme no
        // llega ni a construir el formulario.
        if (http.ContentLength > MaxStatementRequestBytes)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge, BankingErrorCodes.RequestTooLarge);
        }

        if (!http.HasFormContentType)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["file"] = ["required"],
            });
        }

        IFormCollection form;
        try
        {
            form = await http.ReadFormAsync(ct);
        }
        catch (BadHttpRequestException ex)
            when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return ApiResults.Problem(
                StatusCodes.Status413PayloadTooLarge, BankingErrorCodes.RequestTooLarge);
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, ApiErrorCodes.RequestInvalid);
        }

        var file = form.Files.GetFile("file");
        var accountId = int.TryParse(form["accountId"], out var parsedAccountId)
            ? parsedAccountId
            : (int?)null;
        var fromDate = form["fromDate"].ToString();
        var toDate = form["toDate"].ToString();

        var errors = new Dictionary<string, string[]>();
        if (file is null || file.Length == 0)
        {
            BankingValidation.Add(errors, "file", "required");
        }
        else
        {
            if (file.Length > MaxStatementBytes)
            {
                BankingValidation.Add(errors, "file", "too_large");
            }

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedStatementExtensions.Contains(extension, StringComparer.Ordinal))
            {
                BankingValidation.Add(errors, "file", "bad_extension");
            }
        }

        if (!BankingValidation.TryParseDate(fromDate, out var from))
        {
            BankingValidation.Add(errors, "fromDate", "invalid_date");
        }

        if (!BankingValidation.TryParseDate(toDate, out var to))
        {
            BankingValidation.Add(errors, "toDate", "invalid_date");
        }

        if (from is not null && to is not null && from > to)
        {
            BankingValidation.Add(errors, "toDate", "before_from");
        }

        if (accountId is <= 0)
        {
            BankingValidation.Add(errors, "accountId", "invalid");
        }

        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        using var memory = new MemoryStream();
        await file!.CopyToAsync(memory, ct);
        memory.Position = 0;

        var result = await importer.ImportAsync(
            memory,
            file.FileName,
            accountId,
            current.MemberId,
            ct,
            from,
            to);

        switch (result.Outcome)
        {
            case BankStatementImportOutcome.FormatError:
                return StatementFormatProblem(result);
            case BankStatementImportOutcome.AccountRequired:
                return ApiResults.Problem(
                    StatusCodes.Status400BadRequest, BankingErrorCodes.AccountRequired);
            case BankStatementImportOutcome.InvalidDateRange:
                return ApiResults.Validation(new Dictionary<string, string[]>
                {
                    ["toDate"] = ["before_from"],
                });
        }

        return Results.Ok(new BankStatementImportResponse(
            result.Outcome == BankStatementImportOutcome.Imported
                ? BankStatementImportStatus.Imported
                : BankStatementImportStatus.AlreadyImported,
            result.Account is null
                ? null
                : new BankAccountSummaryResponse(
                    result.Account.Id,
                    result.Account.DisplayName,
                    BankAccountDisplay.MaskIban(result.Account.Iban)),
            result.Import?.ImportedAtUtc,
            result.NewRows,
            result.DuplicateRows,
            result.SkippedBeforeDate,
            result.SkippedAfterDate,
            result.Import?.FirstBookingDate,
            result.Import?.LastBookingDate,
            result.BalanceWarningRow));
    }

    // El error de formato lleva el código estable y, si el parser lo sabe,
    // la fila del fichero (lo mismo que enseñaba la página).
    private static IResult StatementFormatProblem(BankStatementImportResult result)
    {
        var extensions = new Dictionary<string, object?>
        {
            ["code"] = BankingErrorCodes.For(result.ErrorCode ?? BankStatementErrorCode.Other),
        };
        if (result.ErrorRow is { } row)
        {
            extensions["row"] = row;
        }

        return Results.Problem(
            title: ReasonPhrases.GetReasonPhrase(StatusCodes.Status400BadRequest),
            statusCode: StatusCodes.Status400BadRequest,
            extensions: extensions);
    }

    // --- Movimientos ------------------------------------------------------

    private static async Task<IResult> ListMovementsAsync(
        int? accountId,
        string? from,
        string? to,
        BankMovementKind? kind,
        BankTransactionStatus? status,
        string? q,
        int? page,
        IBankMovementService movements,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (!BankingValidation.TryParseDate(from, out var fromDate))
        {
            BankingValidation.Add(errors, "from", "invalid_date");
        }

        if (!BankingValidation.TryParseDate(to, out var toDate))
        {
            BankingValidation.Add(errors, "to", "invalid_date");
        }

        if (page is < 1)
        {
            BankingValidation.Add(errors, "page", "min");
        }

        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var result = await movements.ListAsync(
            new BankMovementQuery(
                accountId,
                fromDate,
                toDate,
                (kind ?? BankMovementKind.All).ToQueryValue(),
                status?.ToString(),
                q,
                page ?? 1,
                MovementPageSize),
            ct);

        return Results.Ok(new BankMovementListResponse(
            [.. result.Accounts.Select(BankingMapping.ToResponse)],
            result.AccountId,
            BankingMapping.ToKind(result.Kind),
            result.Status,
            result.Search,
            [.. result.Rows.Select(BankingMapping.ToResponse)],
            result.PageNumber,
            result.PageCount,
            MovementPageSize,
            result.TotalCount,
            result.TotalIncomes,
            result.TotalExpenses,
            result.TotalBalance));
    }

    // --- Revisar ingresos -------------------------------------------------

    private static async Task<IResult> GetReconciliationAsync(
        int? accountId,
        int? page,
        IReconciliationReviewService review,
        CancellationToken ct)
    {
        if (page is < 1)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["page"] = ["min"],
            });
        }

        var list = await review.LoadAsync(accountId, page ?? 1, ct);
        return Results.Ok(list is null
            ? new ReconcileListResponse(
                [], null, [], 0, 1, 1, ReconcileRules.PageSize, 0)
            : list.ToResponse());
    }

    private static async Task<IResult> SearchMembersAsync(
        int transactionId,
        string? q,
        int? accountId,
        int? page,
        IReconciliationReviewService review,
        CancellationToken ct)
    {
        if (page is < 1)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["page"] = ["min"],
            });
        }

        var result = await review.SearchMembersAsync(
            accountId, page ?? 1, transactionId, q, ct);
        if (result is null)
        {
            return ApiResults.NotFound(BankingErrorCodes.NotFound);
        }

        return Results.Ok(new ReconcileMemberSearchResponse(
            transactionId,
            result.TransactionOnPage,
            [.. result.Members.Select(BankingMapping.ToResponse)]));
    }

    private static async Task<IResult> ConfirmAsync(
        int transactionId,
        ReconcileConfirmRequest request,
        IReconciliationReviewService review,
        ICurrentMember current,
        CancellationToken ct)
    {
        var errors = BankingValidation.ValidateConfirm(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        // La transacción única y el reparto entre cuotas los hace el
        // servicio: aquí solo se arma el comando con lo que llegó.
        try
        {
            await review.ConfirmAsync(
                new ReconcileConfirmCommand(
                    transactionId,
                    request.MemberId!.Value,
                    request.ChargeIds ?? [],
                    request.ChosenMonth,
                    request.ExtraChargeIds ?? [],
                    request.LearnAlias,
                    request.AllowOverpayment,
                    reviewer.Value),
                ct);
        }
        catch (FeeOverpaymentException)
        {
            // FeesExceptionTranslator también conoce esta excepción y se
            // registra antes; en una ruta de banco el código tiene que ser
            // banking.overpayment.
            return ApiResults.Conflict(BankingErrorCodes.Overpayment);
        }
        catch (FeeChargeOutsideMembershipException)
        {
            return ApiResults.Problem(
                StatusCodes.Status400BadRequest, BankingErrorCodes.ChargeOutsideMembership);
        }

        return await DoneResultAsync(transactionId, review, ct);
    }

    private static async Task<IResult> MarkNotAFeeAsync(
        int transactionId,
        IPaymentReconciliationService reconciliation,
        IReconciliationReviewService review,
        ICurrentMember current,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        await reconciliation.MarkNotAFeeAsync(transactionId, reviewer.Value, ct);
        return await DoneResultAsync(transactionId, review, ct);
    }

    private static async Task<IResult> IgnoreAsync(
        int transactionId,
        IPaymentReconciliationService reconciliation,
        IReconciliationReviewService review,
        ICurrentMember current,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        await reconciliation.IgnoreAsync(transactionId, reviewer.Value, ct);
        return await DoneResultAsync(transactionId, review, ct);
    }

    private static async Task<IResult> UndoAsync(
        int transactionId,
        IPaymentReconciliationService reconciliation,
        IReconciliationReviewService review,
        CancellationToken ct)
    {
        await reconciliation.UndoAsync(transactionId, ct);
        return await DoneResultAsync(transactionId, review, ct);
    }

    // La masiva actúa sobre todos los pendientes de la cuenta, no solo sobre
    // la página visible, y usa el umbral fijo de la pantalla.
    private static async Task<IResult> ConfirmAllAsync(
        ReconcileBulkConfirmRequest request,
        IPaymentReconciliationService reconciliation,
        ICurrentMember current,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.AccountId is null)
        {
            BankingValidation.Add(errors, "accountId", "required");
        }
        else if (request.AccountId <= 0)
        {
            BankingValidation.Add(errors, "accountId", "invalid");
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

        var result = await reconciliation.ConfirmAllAsync(
            request.AccountId!.Value,
            ReconcileRules.DefaultMinScore,
            reviewer.Value,
            ct);

        return Results.Ok(new ReconcileBulkConfirmResponse(
            result.Confirmed, result.Skipped));
    }

    private static async Task<IResult> GetDoneAsync(
        int transactionId,
        IReconciliationReviewService review,
        CancellationToken ct) =>
        await DoneResultAsync(transactionId, review, ct);

    private static async Task<IResult> DoneResultAsync(
        int transactionId,
        IReconciliationReviewService review,
        CancellationToken ct)
    {
        var done = await review.GetDoneAsync(transactionId, ct);
        return done is null
            ? ApiResults.NotFound(
                BankingErrorCodes.For(ReconciliationErrorCode.TransactionNotFound))
            : Results.Ok(done.ToResponse(transactionId));
    }
}
