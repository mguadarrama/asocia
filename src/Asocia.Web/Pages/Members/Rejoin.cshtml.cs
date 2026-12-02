using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Secretary)]
public sealed class RejoinModel(
    IMemberDirectoryService directory,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? NewJoinedOn { get; set; }

    public MemberSummary? Member { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var form = await directory.GetRejoinFormAsync(id, ct);
        if (form is null)
        {
            return NotFound();
        }

        Member = form.Member;
        NewJoinedOn ??= form.Today;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await directory.GetMemberAsync(id, ct);
        if (member is null)
        {
            return NotFound();
        }

        Member = member;

        if (NewJoinedOn is null)
        {
            ModelState.AddModelError(nameof(NewJoinedOn), text["Val_Required"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await registry.RejoinAsync(new MemberRejoinCommand(id, NewJoinedOn!.Value), ct);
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
