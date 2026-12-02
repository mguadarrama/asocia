using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Secretary)]
public sealed class LeaveModel(
    IMemberDirectoryService directory,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public DateOnly? LeftOn { get; set; }

    [BindProperty]
    public LeaveReason? LeaveReason { get; set; }

    public MemberSummary? Member { get; private set; }

    // Meses posteriores sin pagos que se anularán al confirmar la baja. Los
    // que ya tienen pagos se quedan, y la página lo avisa.
    public int ChargesToCancel { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var form = await directory.GetLeaveFormAsync(id, LeftOn, ct);
        if (form is null)
        {
            return NotFound();
        }

        Member = form.Member;
        ChargesToCancel = form.ChargesToCancel;
        LeftOn ??= form.DefaultLeftOn;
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
            var error = await registry.LeaveAsync(
                new MemberLeaveCommand(id, LeftOn!.Value, LeaveReason!.Value), ct);
            if (error is { } code)
            {
                ModelState.AddModelError(
                    string.Empty,
                    MemberViolationText.ForForm(new(string.Empty, code), text));
                return Page();
            }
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
