using System.Globalization;
using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Board)]
public sealed class DetailsModel(
    IMemberDirectoryService directory,
    LocalTime clock,
    IAuthorizationService authorization,
    IMemberInvitationService invitations,
    IMemberAnonymizer anonymizer,
    IMemberRegistryService registry,
    ICurrentMember current,
    IStringLocalizer<MembersText> text) : PageModel
{
    public MemberSummary? Member { get; private set; }

    public List<MemberHistoryItem> History { get; private set; } = [];

    // Nombre de quien hizo cada entrada del historial, sacado de su ficha
    // (nunca guardado en el historial). Si esa ficha está anonimizada, el
    // nombre es «Exsocio nº X».
    public IReadOnlyDictionary<int, string> HistoryActorNames { get; private set; } =
        new Dictionary<int, string>();

    public bool IsAnonymized => Member?.AnonymizedAtUtc is not null;

    // Solo un administrador puede anonimizar, y solo a un exsocio que aún
    // conserve sus datos.
    public bool CanAnonymize { get; private set; }

    // Si la baja todavía no ha superado el plazo de conservación, solo se
    // puede anonimizar marcando que el exsocio lo ha pedido.
    public bool RetentionElapsed { get; private set; }

    public bool RequiresSuppressionRequest => CanAnonymize && !RetentionElapsed;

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
        Member?.RecurringFeeTypeName ?? text["RecurringFee_None"].Value;

    // Importe efectivo: el propio o, si no hay, el del tipo.
    public string? RecurringFeeAmountText =>
        Member?.EffectiveRecurringFeeAmount is { } amount
            ? amount.ToString("N2") + " €"
            : null;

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

        var isAdmin = (await authorization.AuthorizeAsync(User, Policies.Admin)).Succeeded;
        CanAnonymize = !IsAnonymized && !Member!.IsActive && isAdmin;
        if (!isAdmin)
        {
            CanConvertToSystemAccount = false;
        }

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

        var result = await registry.ConvertToSystemAccountAsync(id, ct);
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

            CanConvertToSystemAccount =
                await registry.CanConvertToSystemAccountAsync(id, ct);
            ConvertError = result switch
            {
                SystemAccountError.NotAdmin => text["Convert_Error_NotAdmin"],
                SystemAccountError.MemberHasData => text["Convert_Error_HasData"],
                _ => text["Convert_Error_Unexpected"],
            };
            return Page();
        }

        // Ya es una cuenta técnica: su ficha vive en Ajustes → Roles.
        return RedirectToPage("/Settings/Roles");
    }

    // Anonimizar los datos personales del exsocio. Exige Admin, antiforgery
    // (automático en Razor Pages), escribir el número de socio y, si el
    // plazo de conservación no ha pasado, marcar que el exsocio lo pidió.
    public async Task<IActionResult> OnPostAnonymizeAsync(
        int id, string? confirmation, bool atMemberRequest, CancellationToken ct)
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

        // El plazo no ha pasado y no llega la marca: se avisa sin llamar al
        // servicio. El servicio lo vuelve a comprobar por su cuenta, igual
        // que el número de socio.
        if (!RetentionElapsed && !atMemberRequest)
        {
            AnonymizeError = text["Anonymize_Error_Retention"];
            CanAnonymize = !IsAnonymized && !Member.IsActive;
            return Page();
        }

        try
        {
            await anonymizer.AnonymizeAsync(
                new MemberAnonymizationCommand(id, adminId.Value, atMemberRequest, confirmation),
                ct);
        }
        catch (MemberAnonymizationException ex)
        {
            AnonymizeError = ex.Error switch
            {
                MemberAnonymizationError.NumberMismatch =>
                    string.Format(text["Anonymize_NumberMismatch"], expected),
                MemberAnonymizationError.NotLeft => text["Anonymize_Error_NotLeft"],
                MemberAnonymizationError.AlreadyAnonymized => text["Anonymize_Error_Already"],
                MemberAnonymizationError.NotAMember => text["Anonymize_Error_NotAMember"],
                MemberAnonymizationError.RetentionNotElapsed => text["Anonymize_Error_Retention"],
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
        var details = await directory.GetDetailsAsync(id, ct);
        if (details is null)
        {
            return false;
        }

        Member = details.Member;
        History = [.. details.History];
        HistoryActorNames = details.HistoryActorNames;
        RetentionElapsed = details.RetentionElapsed;
        HasPendingCharges = details.HasPendingCharges;
        CanConvertToSystemAccount = details.CanConvertToSystemAccount;
        return true;
    }
}
