using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Quien debe que: cuotas con filtros por estado (pendientes y parciales
// por defecto), tipo, ano del periodo y socio. Totales sin las anuladas.
// El mes siguiente, generado por adelantado, no sale como pendiente hasta
// que vence (DueDate posterior a hoy).
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    TimeProvider timeProvider,
    LocalTime clock,
    IRecurringFeeService recurring,
    IFeeChargeQueryService query,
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

    public List<FeeChargeItem> Rows { get; private set; } = [];

    public List<FeeTypeOption> FeeTypes { get; private set; } = [];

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

        var page = await query.ListAsync(Query(), ct);
        Status = page.Status.ToWireValue();
        FeeTypes = [.. page.FeeTypes];
        Rows = [.. page.Rows];
        TotalCount = page.Totals.Count;
        TotalAmount = page.Totals.Amount;
        TotalPaid = page.Totals.Paid;
        TotalPending = page.Totals.Pending;
    }

    // Exporta lo mismo que muestra la lista, con el formato de socios.
    public async Task<IActionResult> OnGetExportAsync(CancellationToken ct)
    {
        var rows = await query.ExportAsync(Query(), ct);
        Status = FeeChargeListStatuses.Parse(Status).ToWireValue();
        var csv = rows.Select(r => new FeeChargeCsvRow(
            r.MemberNumber ?? 0,
            r.MemberName,
            r.FeeTypeName,
            r.Concept,
            FeeChargeCsvExporter.FormatDate(r.PeriodStart),
            FeeChargeCsvExporter.FormatDate(r.PeriodEnd),
            FeeChargeCsvExporter.FormatAmount(r.Amount),
            FeeChargeCsvExporter.FormatAmount(r.Paid),
            FeeChargeCsvExporter.FormatAmount(r.Pending),
            FeeChargeCsvExporter.FormatDate(r.DueDate),
            ChargePresentation.StatusLabel(localizer, r)));
        var bytes = FeeChargeCsvExporter.Export(csv);
        return File(bytes, "text/csv; charset=utf-8", "cuotas.csv");
    }

    private FeeChargeListQuery Query() => new(Status, FeeTypeId, Year, Member);
}
