using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Genera las cuotas de un tipo periodico: se elige tipo y ano, se muestra
// la lista de periodos del IFeePeriodCalculator y, antes de confirmar, una
// vista previa con cuantas cuotas se crearan y cuantos socios ya la tenian.
[Authorize(Policy = Policies.Treasury)]
public sealed class GenerateModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IFeePeriodCalculator periods,
    IFeeChargeService charges,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public int? FeeTypeId { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? Year { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? PeriodStart { get; set; }

    [BindProperty]
    public string? AmountText { get; set; }

    [BindProperty]
    public string? Concept { get; set; }

    [BindProperty]
    public DateOnly? DueDate { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public List<FeeType> FeeTypes { get; private set; } = [];

    public FeeType? SelectedType { get; private set; }

    public List<FeePeriodRange> PeriodRanges { get; private set; } = [];

    public FeePeriodRange? SelectedRange { get; private set; }

    public int CurrentYear { get; private set; }

    public bool HasPreview { get; private set; }

    public int ToCreate { get; private set; }

    public int AlreadyExisted { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        CurrentYear = DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime)).Year;
        Year ??= CurrentYear;
        FeeTypes = await db.FeeTypes
            .AsNoTracking()
            .Where(t => t.Kind == FeeKind.Periodic && t.IsActive)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

        if (FeeTypeId.HasValue)
        {
            SelectedType = FeeTypes.FirstOrDefault(t => t.Id == FeeTypeId.Value);
        }

        if (SelectedType is null)
        {
            return;
        }

        PeriodRanges = periods.GetPeriods(SelectedType.Period, Year.Value).ToList();
        SelectedRange = PeriodRanges.FirstOrDefault(r =>
            r.Start.ToString("yyyy-MM-dd") == (PeriodStart?.Trim() ?? ""));

        if (SelectedRange is null)
        {
            return;
        }

        var start = SelectedRange.Start;
        var activeCount = await db.Members
            .OnlyRealMembers()
            .CountAsync(m => m.JoinedOn <= start && (m.LeftOn == null || m.LeftOn > start), ct);
        var existingCount = await db.FeeCharges
            .CountAsync(c => c.FeeTypeId == SelectedType.Id && c.PeriodStart == start, ct);

        ToCreate = Math.Max(0, activeCount - existingCount);
        AlreadyExisted = activeCount - ToCreate;
        HasPreview = true;

        AmountText ??= MoneyText.Format(SelectedType.DefaultAmount);
        Concept ??= DefaultConcept(SelectedType, SelectedRange);
        DueDate ??= SelectedRange.End;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var feeType = FeeTypeId.HasValue
            ? await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == FeeTypeId.Value, ct)
            : null;
        if (feeType is null || feeType.Kind != FeeKind.Periodic)
        {
            ModelState.AddModelError(nameof(FeeTypeId), localizer["Val_SelectType"]);
        }

        FeePeriodRange? range = null;
        if (feeType is not null && DateText.TryParse(PeriodStart, out var start))
        {
            range = periods.GetPeriods(feeType.Period, Year ?? start.Year)
                .FirstOrDefault(r => r.Start == start);
        }

        if (range is null)
        {
            ModelState.AddModelError(nameof(PeriodStart), localizer["Val_SelectPeriod"]);
        }

        if (!MoneyText.TryParse(AmountText, out var amount))
        {
            ModelState.AddModelError(
                nameof(AmountText),
                string.IsNullOrWhiteSpace(AmountText)
                    ? localizer["Validation_AmountRequired"]
                    : localizer["Validation_AmountInvalid"]);
        }
        else if (amount <= 0)
        {
            ModelState.AddModelError(nameof(AmountText), localizer["Validation_AmountPositive"]);
        }
        else if (MoneyText.DecimalPlaces(amount) > 2)
        {
            ModelState.AddModelError(nameof(AmountText), localizer["Validation_AmountDecimals"]);
        }

        var concept = Concept?.Trim() ?? "";
        if (concept.Length == 0)
        {
            ModelState.AddModelError(nameof(Concept), localizer["Val_Required"]);
        }
        else if (concept.Length > 200)
        {
            ModelState.AddModelError(nameof(Concept), localizer["Validation_NameTooLong"]);
        }

        if (DueDate is null)
        {
            ModelState.AddModelError(nameof(DueDate), localizer["Val_Required"]);
        }

        if (!ModelState.IsValid || feeType is null || range is null || DueDate is null)
        {
            await OnGetAsync(ct);
            return Page();
        }

        await charges.GenerateForPeriodAsync(
            feeType.Id, range.Start, range.End, DueDate.Value, amount, concept, ct);

        return RedirectToPage("Index", new { FeeTypeId = feeType.Id, Year = range.Start.Year });
    }

    private static string DefaultConcept(FeeType feeType, FeePeriodRange range) =>
        feeType.Period == FeePeriod.Annual
            ? $"{feeType.Name} {range.Start.Year}"
            : $"{feeType.Name} {range.Start:MM/yyyy}\u2013{range.End:MM/yyyy}";
}
