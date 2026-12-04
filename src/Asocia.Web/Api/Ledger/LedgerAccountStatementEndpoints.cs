using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Localization;

namespace Asocia.Web.Api.Ledger;

// Endpoint del Estado de cuentas. Hace lo mismo que
// Pages/Ledger/Statement: resuelve los mismos filtros y llama a
// IAccountStatementReport. Los rangos rápidos se resuelven en el servidor con
// la zona horaria de Ajustes.
internal static class LedgerAccountStatementEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // El Estado de cuentas lo ve la Junta entera; el resto de Caja, solo
        // Tesorería (docs/roles.md).
        api.MapGet("/account-statement", GetAccountStatementAsync)
            .RequireAuthorization(Policies.TreasuryRead)
            .WithName("LedgerAccountStatementGet")
            .WithTags("Ledger")
            .Produces<AccountStatementResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> GetAccountStatementAsync(
        string? from,
        string? to,
        string? range,
        IAccountStatementReport report,
        TimeProvider timeProvider,
        LocalTime clock,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        if (!LedgerValidation.TryParseDate(from, out var fromDate))
        {
            LedgerValidation.Add(errors, "from", "invalid_date");
        }

        if (!LedgerValidation.TryParseDate(to, out var toDate))
        {
            LedgerValidation.Add(errors, "to", "invalid_date");
        }

        var rangeKey = string.IsNullOrWhiteSpace(range) ? null : range.Trim();
        if (rangeKey is not null and not ("year" or "previous" or "last12"))
        {
            LedgerValidation.Add(errors, "range", "invalid");
        }

        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var today = DateOnly.FromDateTime(
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var (start, end) = ResolveRange(fromDate, toDate, rangeKey, today);
        if (end < start)
        {
            (start, end) = (end, start);
        }

        var statement = await report.BuildAsync(start, end, ct);
        return Results.Ok(statement.ToResponse());
    }

    // Mismos rangos rápidos que la página: «Este año», «Año anterior» y
    // «Últimos 12 meses».
    private static (DateOnly From, DateOnly To) ResolveRange(
        DateOnly? from, DateOnly? to, string? range, DateOnly today) =>
        range switch
        {
            "year" => (new DateOnly(today.Year, 1, 1), today),
            "previous" => (
                new DateOnly(today.Year - 1, 1, 1),
                new DateOnly(today.Year - 1, 12, 31)),
            "last12" => (new DateOnly(today.Year, today.Month, 1).AddMonths(-11), today),
            _ => (
                from ?? new DateOnly(today.Year, 1, 1),
                to ?? today),
        };
}
