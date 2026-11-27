using Asocia.Core.Fees;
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
public sealed class EditModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IMemberRegistryService registry,
    IMemberInvitationService invitations,
    IRecurringFeeService recurring,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public MemberFormInput Input { get; set; } = new();

    public string MemberName { get; private set; } = "";

    public List<FeeType> MonthlyFeeTypes { get; private set; } = [];

    // El email es la llave del login: si la ficha tiene algun cargo, solo
    // un Admin puede cambiarlo. El secretario sigue editando el resto.
    public bool CanEditEmail { get; private set; } = true;

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            // Las cuentas técnicas se administran en Ajustes → Roles.
            return NotFound();
        }

        MemberName = member.FullName;
        CanEditEmail = await CanEditEmailAsync(member, ct);
        MonthlyFeeTypes = await MonthlyTypesAsync(ct);
        Input = new MemberFormInput
        {
            MemberNumber = member.MemberNumber ?? 0,
            FirstName = member.FirstName,
            LastName = member.LastName,
            Email = member.Email,
            Phone = member.Phone,
            NationalId = member.NationalId,
            Alias = member.Alias,
            CoHolderName = member.CoHolderName,
            JoinedOn = member.JoinedOn,
            RecurringFeeTypeId = member.RecurringFeeTypeId,
            RecurringFeeAmountText = member.RecurringFeeAmount.HasValue
                ? Pages.Fees.MoneyText.Format(member.RecurringFeeAmount.Value)
                : null,
            RecurringFeeAmount = member.RecurringFeeAmount,
        };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var member = await db.Members.AsNoTracking().OnlyRealMembers()
            .FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            // Las cuentas técnicas se administran en Ajustes → Roles.
            return NotFound();
        }

        MemberName = member.FullName;
        CanEditEmail = await CanEditEmailAsync(member, ct);
        MonthlyFeeTypes = await MonthlyTypesAsync(ct);
        var oldEmail = member.Email;
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MemberFormValidator.Validate(Input, today, text, ModelState);
        MemberFormValidator.ValidateRecurringFee(
            Input, MonthlyFeeTypes.Select(t => t.Id).ToList(), text, ModelState);
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var oldFeeTypeId = member.RecurringFeeTypeId;
        var oldAmount = member.RecurringFeeAmount;
        var oldJoinedOn = member.JoinedOn;
        try
        {
            // El flag sale de la sesión, no del formulario: el servicio
            // vuelve a comprobarlo porque el POST se puede manipular.
            await registry.UpdateAsync(
                id, Input.ToMember(), ct, actorIsAdmin: User.IsInRole(nameof(AppRole.Admin)));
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

        // El registro no toca la cuota mensual (vive en otro módulo): se
        // guarda aquí mismo. Si cambia la cuota o la fecha de alta, se
        // generan los meses que falten.
        var tracked = await db.Members.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (tracked is null)
        {
            return NotFound();
        }

        tracked.RecurringFeeTypeId = Input.RecurringFeeTypeId;
        tracked.RecurringFeeAmount = Input.RecurringFeeAmount;
        await db.SaveChangesAsync(ct);

        if (Input.RecurringFeeTypeId.HasValue
            && (Input.RecurringFeeTypeId != oldFeeTypeId
                || Input.RecurringFeeAmount != oldAmount
                || Input.JoinedOn != oldJoinedOn))
        {
            await recurring.EnsureChargesAsync(today, ct);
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

    private async Task<List<FeeType>> MonthlyTypesAsync(CancellationToken ct) =>
        await db.FeeTypes.AsNoTracking()
            .Where(t => t.IsActive && t.Kind == FeeKind.Periodic && t.Period == FeePeriod.Monthly)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

    // Un Admin siempre puede; el resto, solo si la ficha no tiene ningún
    // cargo (una persona sin cargo no puede quedarse con otra cuenta).
    private async Task<bool> CanEditEmailAsync(Member member, CancellationToken ct) =>
        User.IsInRole(nameof(AppRole.Admin))
        || !await db.MemberRoles.AnyAsync(r => r.MemberId == member.Id, ct);
}
