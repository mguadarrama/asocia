using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class EditModel(IFeeTypeService types, IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    [BindProperty]
    public FeeTypeInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        var feeType = await types.GetAsync(id, cancellationToken);
        if (feeType is null)
        {
            return NotFound();
        }

        Input = FeeTypeInput.FromValues(feeType);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken cancellationToken)
    {
        if (!Input.TryValidate(ModelState, L, out var amount))
        {
            return Page();
        }

        try
        {
            await types.UpdateAsync(id, Input.ToCommand(amount), cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (FeeValidationException ex)
        {
            AddValidationErrors(ex);
            return Page();
        }

        return RedirectToPage("Index");
    }

    private void AddValidationErrors(FeeValidationException ex)
    {
        foreach (var violation in ex.Violations)
        {
            ModelState.AddModelError(
                $"Input.{violation.Field}",
                FeeValidationMessages.For(L, violation.Code));
        }
    }
}
