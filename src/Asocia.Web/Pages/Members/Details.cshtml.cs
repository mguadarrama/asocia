using System.Globalization;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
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
    IMemberAnonymizer anonymizer,
    ICurrentMember current,
    IStringLocalizer<MembersText> text) : PageModel
{
    public Member? Member { get; private set; }

    public List<MemberHistoryEntry> History { get; private set; } = [];

    public bool IsMinor { get; private set; }

    public bool IsAnonymized => Member?.AnonymizedAtUtc is not null;

    // Solo un administrador puede anonimizar, y solo a un exsocio que aún
    // conserve sus datos.
    public bool CanAnonymize { get; private set; }

    public bool HasPendingCharges { get; private set; }

    public string? AnonymizeError { get; private set; }

    // Un socio con rol Admin y sin cuotas, pagos ni apuntes se puede
    // convertir en cuenta técnica (el administrador inicial de las
    // instalaciones que ya existen).
    public bool CanConvertToSystemAccount { get; private set; }

    public string? ConvertError { get; private set; }

    [TempData]
    public bool Anonymized { get; set; }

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
        if (!await LoadAsync(id, ct))
        {
            return NotFound();
        }

        CanAnonymize = !IsAnonymized
            && !Member!.IsActive
            && (await authorization.AuthorizeAsync(User, Policies.Admin)).Succeeded;
        CanConvertToSystemAccount =
            (await authorization.AuthorizeAsync(User, Policies.Admin)).Succeeded
            && await SystemAccountService.CanConvertAsync(db, id, ct);
        return Page();
    }

    // Convertir el socio en cuenta técnica: le quita el número, la cuota y
    // las fechas de socio. Solo con Admin y solo si no tiene datos.
    public async Task<IActionResult> OnPostConvertToSystemAccountAsync(
        int id, CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Admin)).Succeeded)
        {
            return Forbid();
        }

        var result = await SystemAccountService.ConvertAsync(db, timeProvider, id, ct);
        if (result != SystemAccountError.None)
        {
            if (result == SystemAccountError.NotFound)
            {
                return NotFound();
            }

            if (!await LoadAsync(id, ct))
            {
                return NotFound();
            }

            CanConvertToSystemAccount = await SystemAccountService.CanConvertAsync(db, id, ct);
            ConvertError = result switch
            {
                SystemAccountError.NotAdmin => text["Convert_Error_NotAdmin"],
                SystemAccountError.MemberHasData => text["Convert_Error_HasData"],
                _ => text["Convert_Error_Unexpected"],
            };
            return Page();
        }

        return RedirectToPage(new { id });
    }

    // Anonimizar los datos personales del exsocio. Exige Admin, antiforgery
    // (automático en Razor Pages) y escribir el número de socio.
    public async Task<IActionResult> OnPostAnonymizeAsync(
        int id, string? confirmation, CancellationToken ct)
    {
        if (!(await authorization.AuthorizeAsync(User, Policies.Admin)).Succeeded)
        {
            return Forbid();
        }

        var adminId = current.MemberId;
        if (adminId is null)
        {
            return Challenge();
        }

        if (!await LoadAsync(id, ct))
        {
            return NotFound();
        }

        CanAnonymize = true;
        var expected = Member!.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
        if (!string.Equals((confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            AnonymizeError = string.Format(text["Anonymize_NumberMismatch"], expected);
            CanAnonymize = !IsAnonymized && !Member.IsActive;
            return Page();
        }

        try
        {
            await anonymizer.AnonymizeAsync(id, adminId.Value, ct);
        }
        catch (MemberAnonymizationException ex)
        {
            AnonymizeError = ex.Error switch
            {
                MemberAnonymizationError.NotLeft => text["Anonymize_Error_NotLeft"],
                MemberAnonymizationError.AlreadyAnonymized => text["Anonymize_Error_Already"],
                MemberAnonymizationError.NotAMember => text["Anonymize_Error_NotAMember"],
                _ => text["Anonymize_Error_Admin"],
            };
            await LoadAsync(id, ct);
            CanAnonymize = !IsAnonymized && !Member!.IsActive;
            CanConvertToSystemAccount = false;
            return Page();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        Anonymized = true;
        return RedirectToPage(new { id });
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

    private async Task<bool> LoadAsync(int id, CancellationToken ct)
    {
        Member = await db.Members.AsNoTracking()
            .Include(m => m.RecurringFeeType)
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (Member is null)
        {
            return false;
        }

        History = await db.MemberHistoryEntries
            .AsNoTracking()
            .Where(h => h.MemberId == id)
            .OrderByDescending(h => h.OccurredAtUtc)
            .ThenByDescending(h => h.Id)
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        IsMinor = Member.IsMinorOn(today);
        HasPendingCharges = !IsAnonymized && !Member.IsActive
            && await db.FeeCharges.AnyAsync(
                c => c.MemberId == id
                    && c.CancelledAtUtc == null
                    && (c.Payments.Sum(p => (decimal?)p.Amount) ?? 0m) < c.Amount,
                ct);
        return true;
    }
}
