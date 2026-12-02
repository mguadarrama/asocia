using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Cuota suelta para un socio: cuotas de ingreso y extraordinarias.
[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(
    TimeProvider timeProvider,
    LocalTime clock,
    IFeeChargeService charges,
    IFeeChargeQueryService query,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty]
    public int? MemberId { get; set; }

    [BindProperty]
    public int? FeeTypeId { get; set; }

    [BindProperty]
    public string? AmountText { get; set; }

    [BindProperty]
    public DateOnly? DueDate { get; set; }

    [BindProperty]
    public string? Concept { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public List<FeeMemberOption> Members { get; private set; } = [];

    public List<FeeTypeOption> FeeTypes { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        DueDate ??= DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!MemberId.HasValue)
        {
            ModelState.AddModelError(nameof(MemberId), localizer["Val_SelectMember"]);
        }

        if (!FeeTypeId.HasValue)
        {
            ModelState.AddModelError(nameof(FeeTypeId), localizer["Val_SelectType"]);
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

        if (DueDate is null)
        {
            ModelState.AddModelError(nameof(DueDate), localizer["Val_Required"]);
        }

        var concept = Concept?.Trim() ?? "";
        if (concept.Length == 0)
        {
            ModelState.AddModelError(nameof(Concept), localizer["Val_Required"]);
        }
        else if (concept.Length > 200)
        {
            ModelState.AddModelError(nameof(Concept), localizer["Validation_ConceptTooLong"]);
        }

        if (!ModelState.IsValid || MemberId is null || FeeTypeId is null || DueDate is null)
        {
            await LoadAsync(ct);
            return Page();
        }

        try
        {
            var charge = await charges.CreateAsync(
                new FeeChargeCreateCommand(
                    MemberId.Value, FeeTypeId.Value, amount, DueDate.Value, concept),
                ct);

            return RedirectToPage("Details", new { id = charge.Id });
        }
        catch (FeeValidationException ex)
        {
            // El socio o el tipo pueden haber cambiado entre el GET y el POST
            // (o venir manipulados): se muestran en el campo que toca, con el
            // mismo texto que antes.
            foreach (var violation in ex.Violations)
            {
                ModelState.AddModelError(
                    violation.Field, FeeValidationMessages.For(localizer, violation.Code));
            }

            await LoadAsync(ct);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var form = await query.GetCreateFormAsync(ct);
        Members = [.. form.Members];
        FeeTypes = [.. form.FeeTypes];
    }
}
