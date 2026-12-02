using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Genera las cuotas de un tipo periodico: se elige tipo y ano, se muestra
// la lista de periodos del IFeePeriodCalculator y, antes de confirmar, una
// vista previa con cuantas cuotas se crearan y cuantos socios ya la tenian.
[Authorize(Policy = Policies.Treasury)]
public sealed class GenerateModel(
    IFeeChargeService charges,
    IFeeChargeQueryService query,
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

    public List<FeeTypeOption> FeeTypes { get; private set; } = [];

    public FeeTypeOption? SelectedType { get; private set; }

    public List<FeePeriodRange> PeriodRanges { get; private set; } = [];

    public FeePeriodRange? SelectedRange { get; private set; }

    public int CurrentYear { get; private set; }

    public bool HasPreview { get; private set; }

    public int ToCreate { get; private set; }

    public int AlreadyExisted { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Apply(await query.GetGenerateFormAsync(FeeTypeId, Year, PeriodStart, ct));

        if (SelectedType is null || SelectedRange is null)
        {
            return;
        }

        AmountText ??= MoneyText.Format(SelectedType.DefaultAmount);
        Concept ??= DefaultConcept(SelectedType, SelectedRange);
        DueDate ??= SelectedRange.End;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        DateOnly? start = DateText.TryParse(PeriodStart, out var parsed) ? parsed : null;
        var year = start?.Year ?? Year;
        Apply(await query.GetGenerateFormAsync(FeeTypeId, year, PeriodStart, ct));

        if (SelectedType is null)
        {
            ModelState.AddModelError(nameof(FeeTypeId), localizer["Val_SelectType"]);
        }

        if (start is null || SelectedRange is null)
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

        if (!ModelState.IsValid || SelectedType is null || SelectedRange is null || DueDate is null)
        {
            await OnGetAsync(ct);
            return Page();
        }

        try
        {
            await charges.GenerateAsync(
                new FeeChargeGenerateCommand(
                    SelectedType.Id,
                    SelectedRange.Start,
                    SelectedRange.End,
                    DueDate.Value,
                    amount,
                    concept),
                ct);
        }
        catch (FeeValidationException ex)
        {
            foreach (var violation in ex.Violations)
            {
                ModelState.AddModelError(
                    violation.Field, FeeValidationMessages.For(localizer, violation.Code));
            }

            await OnGetAsync(ct);
            return Page();
        }

        return RedirectToPage("Index", new { FeeTypeId = SelectedType.Id, Year = SelectedRange.Start.Year });
    }

    private void Apply(FeeChargeGenerateForm form)
    {
        FeeTypes = [.. form.FeeTypes];
        SelectedType = form.SelectedType;
        PeriodRanges = [.. form.PeriodRanges];
        SelectedRange = form.SelectedRange;
        Year = form.Year;
        CurrentYear = form.CurrentYear;
        HasPreview = form.HasPreview;
        ToCreate = form.ToCreate;
        AlreadyExisted = form.AlreadyExisted;
    }

    private static string DefaultConcept(FeeTypeOption feeType, FeePeriodRange range) =>
        feeType.Period == FeePeriod.Annual
            ? $"{feeType.Name} {range.Start.Year}"
            : $"{feeType.Name} {range.Start:MM/yyyy}\u2013{range.End:MM/yyyy}";
}
