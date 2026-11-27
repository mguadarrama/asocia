using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Quien debe que: cuotas con filtros por estado (pendientes y parciales
// por defecto), tipo, ano del periodo y socio. Totales sin las anuladas.
// El mes siguiente, generado por adelantado, no sale como pendiente hasta
// que vence (DueDate posterior a hoy).
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IRecurringFeeService recurring,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Status { get; set; } = "open";

    [BindProperty(SupportsGet = true)]
    public int? FeeTypeId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? Year { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Member { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public List<ChargeRow> Rows { get; private set; } = [];

    public List<FeeType> FeeTypes { get; private set; } = [];

    public int TotalCount { get; private set; }

    public decimal TotalAmount { get; private set; }

    public decimal TotalPaid { get; private set; }

    public decimal TotalPending { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        // Los meses se generan solos: al abrir la lista se crean los que
        // falten (hasta el mes siguiente, por los que pagan por adelantado).
        var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        await recurring.EnsureChargesAsync(today, ct);

        Status = NormalizedStatus(Status);
        FeeTypes = await db.FeeTypes.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        Rows = await LoadRowsAsync(ct);
        ComputeTotals();
    }

    // Exporta lo mismo que muestra la lista, con el formato de socios.
    public async Task<IActionResult> OnGetExportAsync(CancellationToken ct)
    {
        Status = NormalizedStatus(Status);
        var rows = await LoadRowsAsync(ct);
        var csv = rows.Select(r => new FeeChargeCsvRow(
            r.Charge.Member?.MemberNumber ?? 0,
            r.Charge.Member?.FullName ?? "",
            r.Charge.FeeType?.Name ?? "",
            r.Charge.Concept,
            FeeChargeCsvExporter.FormatDate(r.Charge.PeriodStart),
            FeeChargeCsvExporter.FormatDate(r.Charge.PeriodEnd),
            FeeChargeCsvExporter.FormatAmount(r.Charge.Amount),
            FeeChargeCsvExporter.FormatAmount(r.Paid),
            FeeChargeCsvExporter.FormatAmount(r.Pending),
            FeeChargeCsvExporter.FormatDate(r.Charge.DueDate),
            StatusText(r)));
        var bytes = FeeChargeCsvExporter.Export(csv);
        return File(bytes, "text/csv; charset=utf-8", "cuotas.csv");
    }

    private async Task<List<ChargeRow>> LoadRowsAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var query = db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Member)
            .Include(c => c.FeeType)
            .Include(c => c.Payments)
            // Una cuenta técnica no es socio: nunca aparece en «Quién debe qué».
            .Where(c => !c.Member!.IsSystemAccount);

        if (FeeTypeId.HasValue)
        {
            query = query.Where(c => c.FeeTypeId == FeeTypeId.Value);
        }

        if (Year.HasValue)
        {
            query = query.Where(c => c.PeriodStart.HasValue && c.PeriodStart.Value.Year == Year.Value);
        }

        var term = Member?.Trim() ?? "";
        if (term.Length > 0)
        {
            var lower = term.ToLowerInvariant();
            query = int.TryParse(term, out var number)
                ? query.Where(c =>
                    c.Member!.MemberNumber == number
                    || c.Member!.FirstName.Contains(term)
                    || c.Member!.LastName.Contains(term)
                    || (c.Member!.Email != null && c.Member!.Email.Contains(lower)))
                : query.Where(c =>
                    c.Member!.FirstName.Contains(term)
                    || c.Member!.LastName.Contains(term)
                    || (c.Member!.Email != null && c.Member!.Email.Contains(lower)));
        }

        var charges = await query
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Member!.MemberNumber)
            .ToListAsync(ct);

        return charges
            .Select(c => ChargePresentation.ToRow(c, today))
            .Where(r => MatchesStatus(r, today))
            .ToList();
    }

    private bool MatchesStatus(ChargeRow row, DateOnly today)
    {
        // El mes siguiente, generado por adelantado, no cuenta como
        // pendiente hasta que vence.
        var due = row.Charge.DueDate <= today;
        return row.Status switch
        {
            FeeChargeStatus.Pending => due,
            FeeChargeStatus.PartiallyPaid => due,
            FeeChargeStatus.Paid => true,
            FeeChargeStatus.Cancelled => true,
            _ => true,
        } && Status switch
        {
            "pending" => row.Status == FeeChargeStatus.Pending,
            "partial" => row.Status == FeeChargeStatus.PartiallyPaid,
            "paid" => row.Status == FeeChargeStatus.Paid,
            "overdue" => row.Overdue,
            "cancelled" => row.Status == FeeChargeStatus.Cancelled,
            "all" => true,
            _ => row.Status is FeeChargeStatus.Pending or FeeChargeStatus.PartiallyPaid,
        };
    }

    private void ComputeTotals()
    {
        var open = Rows.Where(r => r.Status != FeeChargeStatus.Cancelled).ToList();
        TotalCount = open.Count;
        TotalAmount = open.Sum(r => r.Charge.Amount);
        TotalPaid = open.Sum(r => r.Paid);
        TotalPending = open.Sum(r => r.Pending);
    }

    private string StatusText(ChargeRow row) => ChargePresentation.StatusLabel(localizer, row);

    private static string NormalizedStatus(string status) =>
        status switch
        {
            "pending" or "partial" or "paid" or "overdue" or "cancelled" or "all" => status,
            _ => "open",
        };
}
