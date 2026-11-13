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
public sealed class EditModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IMemberRegistryService registry,
    IMemberInvitationService invitations,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public MemberFormInput Input { get; set; } = new();

    public string MemberName { get; private set; } = "";

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            return NotFound();
        }

        MemberName = member.FullName;
        Input = new MemberFormInput
        {
            MemberNumber = member.MemberNumber,
            FirstName = member.FirstName,
            LastName = member.LastName,
            Email = member.Email,
            Phone = member.Phone,
            NationalId = member.NationalId,
            BirthDate = member.BirthDate,
            Address = member.Address,
            Alias = member.Alias,
            CoHolderName = member.CoHolderName,
            JoinedOn = member.JoinedOn,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            return NotFound();
        }

        MemberName = member.FullName;
        var oldEmail = member.Email;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MemberFormValidator.Validate(Input, today, text, ModelState);
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await registry.UpdateAsync(id, Input.ToMember(), ct);
        }
        catch (MemberValidationException ex)
        {
            MemberFormValidator.AddServiceErrors(ex, "Input.", text, ModelState);
            return Page();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        // Si el email ha cambiado y la casilla está marcada, se invita al
        // email nuevo. Sin cambio de email no se invita, aunque esté marcada.
        var newEmail = Input.ToMember().Email;
        if (Input.SendInvitation && !string.Equals(oldEmail, newEmail, StringComparison.Ordinal))
        {
            await invitations.InviteAsync(id, ct);
        }

        return RedirectToPage("Details", new { id });
    }
}
