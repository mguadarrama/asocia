using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Secretary)]
public sealed class CreateModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public MemberFormInput Input { get; set; } = new();

    public IStringLocalizer<MembersText> Text => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var max = await db.Members.MaxAsync(m => (int?)m.MemberNumber, ct);
        Input.MemberNumber = (max ?? 0) + 1;
        Input.JoinedOn = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MemberFormValidator.Validate(Input, today, text, ModelState);
        if (!ModelState.IsValid)
        {
            return Page();
        }

        Member member;
        try
        {
            member = await registry.CreateAsync(Input.ToMember(), ct);
        }
        catch (MemberValidationException ex)
        {
            MemberFormValidator.AddServiceErrors(ex, "Input.", text, ModelState);
            return Page();
        }

        return RedirectToPage("Details", new { id = member.Id });
    }
}
