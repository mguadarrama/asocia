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
            JoinedOn = member.JoinedOn,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            return NotFound();
        }

        MemberName = member.FullName;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MemberFormValidator.Validate(Input, today, text, ModelState);

        var email = MemberCsvParser.NormalizeEmail(Input.Email);
        if (email is not null && await db.Members.AnyAsync(m => m.Id != id && m.Email == email, ct))
        {
            ModelState.AddModelError($"Input.{nameof(MemberFormInput.Email)}", text["Val_EmailTaken"]);
        }

        if (await db.Members.AnyAsync(m => m.Id != id && m.MemberNumber == Input.MemberNumber, ct))
        {
            ModelState.AddModelError($"Input.{nameof(MemberFormInput.MemberNumber)}", text["Val_NumberTaken"]);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var before = new Member
        {
            MemberNumber = member.MemberNumber,
            FirstName = member.FirstName,
            LastName = member.LastName,
            Email = member.Email,
            Phone = member.Phone,
            NationalId = member.NationalId,
            BirthDate = member.BirthDate,
            Address = member.Address,
            JoinedOn = member.JoinedOn,
        };

        member.MemberNumber = Input.MemberNumber;
        member.FirstName = Input.FirstName.Trim();
        member.LastName = Input.LastName.Trim();
        member.Email = email;
        member.Phone = BlankToNull(Input.Phone);
        member.NationalId = BlankToNull(Input.NationalId);
        member.BirthDate = Input.BirthDate;
        member.Address = BlankToNull(Input.Address);
        member.JoinedOn = Input.JoinedOn;
        member.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        var changed = MemberChanges.Detect(before, member);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(string.Empty, text["Val_SaveConflict"]);
            return Page();
        }

        if (changed.Count > 0)
        {
            db.MemberHistoryEntries.Add(new MemberHistoryEntry
            {
                MemberId = member.Id,
                OccurredAtUtc = member.UpdatedAtUtc,
                Kind = MemberHistoryKind.DataChanged,
                // Solo los nombres de los campos, nunca los valores (RGPD).
                Details = string.Join(", ", changed),
            });
            await db.SaveChangesAsync(ct);
        }

        return RedirectToPage("Details", new { id = member.Id });
    }

    private static string? BlankToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
