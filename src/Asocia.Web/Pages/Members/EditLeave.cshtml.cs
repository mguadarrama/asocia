using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

// Corregir la fecha y el motivo de una baja ya hecha. Solo para socios de
// baja y con el mismo permiso que darla (Secretary). Los meses de cuota
// posteriores sin pagos se anulan en el servicio.
[Authorize(Policy = Policies.Secretary)]
public sealed class EditLeaveModel(
    IMemberDirectoryService directory,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? LeftOn { get; set; }

    [BindProperty]
    public LeaveReason? LeaveReason { get; set; }

    public MemberSummary? Member { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var member = await directory.GetMemberAsync(id, ct);
        if (member is null || member.IsActive)
        {
            return NotFound();
        }

        Member = member;
        LeftOn = member.LeftOn;
        LeaveReason = member.LeaveReason;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await directory.GetMemberAsync(id, ct);
        if (member is null || member.IsActive)
        {
            return NotFound();
        }

        Member = member;

        if (LeftOn is null)
        {
            ModelState.AddModelError(nameof(LeftOn), text["Val_Required"]);
        }

        if (LeaveReason is null)
        {
            ModelState.AddModelError(nameof(LeaveReason), text["Val_LeaveReasonRequired"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await registry.UpdateLeaveAsync(
                new MemberLeaveUpdateCommand(id, LeftOn!.Value, LeaveReason!.Value), ct);
        }
        catch (MemberValidationException ex)
        {
            MemberFormValidator.AddServiceErrors(ex, "", text, ModelState);
            return Page();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        return RedirectToPage("Details", new { id });
    }
}
