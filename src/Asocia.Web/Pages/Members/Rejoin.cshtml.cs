using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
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
public sealed class RejoinModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? NewJoinedOn { get; set; }

    public Member? Member { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking().OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return NotFound();
        }

        NewJoinedOn ??= DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            return NotFound();
        }

        Member = member;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        if (NewJoinedOn is null)
        {
            ModelState.AddModelError(nameof(NewJoinedOn), text["Val_Required"]);
        }
        else if (NewJoinedOn.Value > today)
        {
            ModelState.AddModelError(nameof(NewJoinedOn), text["Val_JoinedFuture"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await registry.RejoinAsync(id, NewJoinedOn!.Value, ct);
        }
        catch (MemberValidationException ex)
        {
            // El único campo del formulario es la fecha: todos los errores
            // de campo van a él; AlreadyActive y EmailRequired son globales.
            foreach (var violation in ex.Violations)
            {
                var key = violation.Code is MemberRuleCode.AlreadyActive or MemberRuleCode.EmailRequired
                    ? string.Empty
                    : nameof(NewJoinedOn);
                ModelState.AddModelError(key, MemberViolationText.ForForm(violation, text));
            }

            return Page();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        return RedirectToPage("Details", new { id });
    }
}
