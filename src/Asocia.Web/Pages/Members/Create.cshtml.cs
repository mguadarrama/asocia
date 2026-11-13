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

        var email = MemberCsvParser.NormalizeEmail(Input.Email);
        if (email is not null && await db.Members.AnyAsync(m => m.Email == email, ct))
        {
            ModelState.AddModelError($"Input.{nameof(MemberFormInput.Email)}", text["Val_EmailTaken"]);
        }

        if (await db.Members.AnyAsync(m => m.MemberNumber == Input.MemberNumber, ct))
        {
            ModelState.AddModelError($"Input.{nameof(MemberFormInput.MemberNumber)}", text["Val_NumberTaken"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var member = new Member
        {
            MemberNumber = Input.MemberNumber,
            FirstName = Input.FirstName.Trim(),
            LastName = Input.LastName.Trim(),
            Email = email,
            Phone = BlankToNull(Input.Phone),
            NationalId = BlankToNull(Input.NationalId),
            BirthDate = Input.BirthDate,
            Address = BlankToNull(Input.Address),
            JoinedOn = Input.JoinedOn,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(member);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, text["Val_SaveConflict"]);
            return Page();
        }

        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Joined,
        });
        await db.SaveChangesAsync(ct);

        return RedirectToPage("Details", new { id = member.Id });
    }

    private static string? BlankToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
