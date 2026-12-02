using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Pages.Ledger;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Lista de movimientos de una cuenta, con filtros, totales y paginación. Los
// datos y las consultas viven en IBankMovementService; la página recoge la
// entrada y prepara la vista.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    IBankMovementService movements,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public const int PageSize = 100;

    public IStringLocalizer<BankingText> L => localizer;

    public IReadOnlyList<BankAccountSummary> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public string? From { get; private set; }

    public string? To { get; private set; }

    public string Kind { get; private set; } = "all";

    public string? Status { get; private set; }

    public string? Query { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    public List<MovementRow> Rows { get; private set; } = [];

    // Totales de todos los movimientos filtrados (no solo de la página).
    // Los gastos se muestran en positivo; el saldo es ingresos menos gastos.
    public decimal TotalIncomes { get; private set; }

    public decimal TotalExpenses { get; private set; }

    public decimal TotalBalance => TotalIncomes - TotalExpenses;

    // Las fechas solo cuentan como filtro activo si se pueden leer.
    public bool DatesFiltered =>
        DateText.TryParse(From, out _) || DateText.TryParse(To, out _);

    public bool HasFilters =>
        DatesFiltered || Kind != "all" || Status is not null || Query is not null;

    public async Task OnGetAsync(
        int? accountId,
        string? from,
        string? to,
        string? kind,
        string? status,
        string? q,
        [FromQuery(Name = "page")] int? page,
        CancellationToken cancellationToken)
    {
        // El campo visible siempre muestra dd/mm/aaaa; en la URL el valor
        // normalizado tambien lo entiende el binder.
        From = NormalizeDate(from);
        To = NormalizeDate(to);

        var result = await movements.ListAsync(
            new BankMovementQuery(
                accountId,
                DateText.TryParse(From, out var fromDate) ? fromDate : null,
                DateText.TryParse(To, out var toDate) ? toDate : null,
                kind,
                status,
                q,
                page ?? 1,
                PageSize),
            cancellationToken);

        Accounts = result.Accounts;
        AccountId = result.AccountId;
        Kind = result.Kind;
        Status = result.Status?.ToString();
        Query = result.Search;
        PageNumber = result.PageNumber;
        PageCount = result.PageCount;
        TotalIncomes = result.TotalIncomes;
        TotalExpenses = result.TotalExpenses;

        var culture = CultureInfo.CurrentCulture;
        Rows = result.Rows
            .Select(row => new MovementRow(
                row,
                row.Concepts.Count == 0
                    ? null
                    : MovementAssignment.CoverageLabel(row.Concepts, culture)))
            .ToList();
    }

    // Si la fecha se entiende, se guarda siempre como dd/mm/aaaa; si no, se
    // conserva lo escrito para que la persona pueda corregirlo.
    private static string? NormalizeDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateText.TryParse(value, out var date)
                ? DateText.Format(date)
                : value.Trim();

    public sealed record MovementRow(BankMovementListItem Movement, string? Coverage);
}
