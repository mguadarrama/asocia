using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Localization;

namespace Asocia.Web.Api.Ledger;

// Endpoints de la pantalla de Caja (apuntes de efectivo) y del cobro de una
// cuota en efectivo. Hacen lo mismo que Pages/Ledger/Cash: validan la forma
// de la entrada, comprueban la política y llaman a los servicios de
// Core/Ledger. Nada de reglas de negocio aquí.
internal static class LedgerCashEntriesEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        var entries = api.MapGroup("/cash-entries")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Ledger");

        entries.MapGet("", ListCashEntriesAsync)
            .WithName("LedgerCashEntriesList")
            .Produces<CashBookPageResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // Buscador de socios del cobro de cuota en efectivo. Va antes de
        // /{id:int} solo por claridad: la restricción de tipo evita el choque.
        entries.MapGet("/fee-members", SearchFeeMembersAsync)
            .WithName("LedgerCashEntriesFeeMembers")
            .Produces<CashFeeMemberSearchResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        entries.MapPost("/fee-payments", RecordFeePaymentAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashEntriesRecordFeePayment")
            .Produces<CashFeePaymentResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        entries.MapGet("/{id:int}", GetCashEntryAsync)
            .WithName("LedgerCashEntriesGet")
            .Produces<CashEntryEditResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        entries.MapPost("", CreateCashEntryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashEntriesCreate")
            .Produces<CashEntryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        entries.MapPut("/{id:int}", UpdateCashEntryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashEntriesUpdate")
            .Produces<CashEntryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        entries.MapDelete("/{id:int}", DeleteCashEntryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashEntriesDelete")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> ListCashEntriesAsync(
        int? cashAccountId,
        string? month,
        string? from,
        string? to,
        int? categoryId,
        ICashBookQueryService query,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (!LedgerValidation.TryParseMonth(month, out var monthDate))
        {
            LedgerValidation.Add(errors, "month", "invalid_date");
        }

        if (!LedgerValidation.TryParseDate(from, out var fromDate))
        {
            LedgerValidation.Add(errors, "from", "invalid_date");
        }

        if (!LedgerValidation.TryParseDate(to, out var toDate))
        {
            LedgerValidation.Add(errors, "to", "invalid_date");
        }

        if (cashAccountId is <= 0)
        {
            LedgerValidation.Add(errors, "cashAccountId", "invalid");
        }

        if (categoryId is <= 0)
        {
            LedgerValidation.Add(errors, "categoryId", "invalid");
        }

        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var page = await query.GetPageAsync(
            new CashBookQuery(cashAccountId, monthDate, fromDate, toDate, categoryId), ct);
        return Results.Ok(page.ToResponse());
    }

    private static async Task<IResult> GetCashEntryAsync(
        int id, ICashBookQueryService query, CancellationToken ct)
    {
        var form = await query.GetEntryAsync(id, ct);
        return form is null
            ? ApiResults.NotFound(LedgerErrorCodes.CashEntryNotFound)
            : Results.Ok(form.ToResponse());
    }

    private static async Task<IResult> CreateCashEntryAsync(
        CashEntryCreateRequest request,
        ICashBookService cashBook,
        ICurrentMember current,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCashEntryCreate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var entry = await cashBook.AddEntryAsync(
            new CashEntryCreateCommand(
                request.CashAccountId!.Value,
                request.Date!.Value,
                request.Description!,
                request.Amount!.Value,
                request.CategoryId,
                reviewer.Value),
            ct);

        return Results.Created(
            $"/api/v1/cash-entries/{entry.Id}", CashEntryItem.From(entry).ToResponse());
    }

    private static async Task<IResult> UpdateCashEntryAsync(
        int id, CashEntryUpdateRequest request, ICashBookService cashBook, CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCashEntryUpdate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        // En un cobro de cuota el servicio rechaza cambiar importe o fecha
        // (InvalidOperationException → ledger.operation_not_allowed).
        var entry = await cashBook.UpdateEntryAsync(
            new CashEntryUpdateCommand(
                id,
                request.Date!.Value,
                request.Description!,
                request.Amount!.Value,
                request.CategoryId),
            ct);

        return Results.Ok(CashEntryItem.From(entry).ToResponse());
    }

    private static async Task<IResult> DeleteCashEntryAsync(
        int id, ICashBookService cashBook, CancellationToken ct)
    {
        await cashBook.DeleteEntryAsync(id, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> SearchFeeMembersAsync(
        string? q,
        ICashBookQueryService query,
        TimeProvider timeProvider,
        LocalTime clock,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var members = await query.SearchFeeMembersAsync(q, today, ct);
        return Results.Ok(new CashFeeMemberSearchResponse(
            [.. members.Select(LedgerMapping.ToResponse)]));
    }

    private static async Task<IResult> RecordFeePaymentAsync(
        CashFeePaymentRequest request,
        ICashBookService cashBook,
        ICurrentMember current,
        TimeProvider timeProvider,
        LocalTime clock,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateFeePayment(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        // Como la página: si no llega fecha, se usa «hoy» en la zona de la
        // asociación, no la fecha UTC.
        var paidOn = request.Date
            ?? DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));

        var entries = await cashBook.RecordFeeCashPaymentAsync(
            new CashFeePaymentCommand(
                request.MemberId!.Value,
                RecurringFeeCalendar.FirstOfMonth(request.Month!.Value),
                request.Amount!.Value,
                paidOn,
                request.CashAccountId!.Value,
                reviewer.Value),
            ct);

        return Results.Ok(new CashFeePaymentResponse(
            [.. entries.Select(entry => CashEntryItem.From(entry).ToResponse())]));
    }
}
