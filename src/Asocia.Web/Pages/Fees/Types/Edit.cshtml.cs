using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Types;

[Authorize(Policy = Policies.Treasury)]
public sealed class EditModel(AsociaDbContext db, IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    [BindProperty]
    public FeeTypeInput Input { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        var feeType = await db.FeeTypes.FindAsync([id], cancellationToken);
        if (feeType is null)
        {
            return NotFound();
        }

        Input = FeeTypeInput.FromEntity(feeType);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken cancellationToken)
    {
        var feeType = await db.FeeTypes.FindAsync([id], cancellationToken);
        if (feeType is null)
        {
            return NotFound();
        }

        if (!Input.TryValidate(ModelState, L, out var amount))
        {
            return Page();
        }

        Input.ApplyTo(feeType, amount);
        await db.SaveChangesAsync(cancellationToken);

        return RedirectToPage("Index");
    }
}
