using Asocia.Core.Fees;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(IFeeTypeService types, IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    [BindProperty]
    public FeeTypeInput Input { get; set; } = new();

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!Input.TryValidate(ModelState, L, out var amount))
        {
            return Page();
        }

        try
        {
            await types.CreateAsync(Input.ToCommand(amount), cancellationToken);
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
