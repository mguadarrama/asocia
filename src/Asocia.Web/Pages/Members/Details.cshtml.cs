using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Board)]
public sealed class DetailsModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IAuthorizationService authorization,
    IMemberInvitationService invitations,
    IStringLocalizer<MembersText> text) : PageModel
{
    public Member? Member { get; private set; }

    public List<MemberHistoryEntry> History { get; private set; } = [];

    public bool IsMinor { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public LocalTime Clock => clock;

    public string LeaveReasonText =>
        Member?.LeaveReason is null ? "" : text[$"LeaveReason_{Member.LeaveReason}"].Value;

    // Cuota mensual del socio, si tiene: nombre del tipo o «Sin cuota».
    public string RecurringFeeText =>
        Member?.RecurringFeeType is null
            ? text["RecurringFee_None"].Value
            : Member.RecurringFeeType.Name;

    // Importe efectivo: el propio o, si no hay, el del tipo.
    public string? RecurringFeeAmountText =>
        Member?.RecurringFeeType is null
            ? null
            : (Member.RecurringFeeAmount ?? Member.RecurringFeeType.DefaultAmount)
                .ToString("N2") + " €";

    // Estado de acceso: último acceso, invitación pendiente o nunca.
    public string AccessStatusText
    {
        get
        {
            if (Member is null)
            {
                return "";
            }

            if (Member.LastLoginAtUtc is not null)
            {
                return string.Format(text["Access_LastLogin"], DateText.Format(clock.ToLocal(Member.LastLoginAtUtc.Value)));
            }

            if (Member.InvitedAtUtc is not null)
            {
                return string.Format(text["Access_Invited"], DateText.Format(clock.ToLocal(Member.InvitedAtUtc.Value)));
            }

            return text["Access_Never"];
        }
    }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking()
            .Include(m => m.RecurringFeeType)
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return NotFound();
        }

        History = await db.MemberHistoryEntries
            .AsNoTracking()
            .Where(h => h.MemberId == id)
            .OrderByDescending(h => h.OccurredAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IsMinor = Member.IsMinorOn(today);
        return Page();
    }

    // Enviar (o reenviar) la invitación al socio. Es un POST con
    // antiforgery y exige los mismos permisos que editar un socio. No se
    // invita a socios de baja ni a socios sin email: el servicio lo decide.
    public async Task<IActionResult> OnPostInviteAsync(int id, CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Secretary)).Succeeded)
        {
            return Forbid();
        }

        try
        {
            await invitations.InviteAsync(id, ct);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        return RedirectToPage(new { id });
    }
}
