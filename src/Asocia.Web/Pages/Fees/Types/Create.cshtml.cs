using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(AsociaDbContext db, IStringLocalizer<FeesText> localizer) : PageModel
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

        var feeType = new FeeType { IsActive = true };
        Input.ApplyTo(feeType, amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync(cancellationToken);

        return RedirectToPage("Index");
    }
}
