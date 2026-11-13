using Asocia.Core.Fees;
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
    IMemberRegistryService registry,
    IMemberInvitationService invitations,
    IRecurringFeeService recurring,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public MemberFormInput Input { get; set; } = new();

    public List<FeeType> MonthlyFeeTypes { get; private set; } = [];

    public IStringLocalizer<MembersText> Text => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var max = await db.Members.MaxAsync(m => (int?)m.MemberNumber, ct);
        Input.MemberNumber = (max ?? 0) + 1;
        Input.JoinedOn = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MonthlyFeeTypes = await MonthlyTypesAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        MonthlyFeeTypes = await MonthlyTypesAsync(ct);
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        MemberFormValidator.Validate(Input, today, text, ModelState);
        MemberFormValidator.ValidateRecurringFee(
            Input, MonthlyFeeTypes.Select(t => t.Id).ToList(), text, ModelState);
        if (!ModelState.IsValid)
        {
            return Page();
        }

        Member member;
        try
        {
            member = await registry.CreateAsync(Input.ToMember(), ct);
        }
        catch (MemberValidationException ex)
        {
            MemberFormValidator.AddServiceErrors(ex, "Input.", text, ModelState);
            return Page();
        }

        // La cuota mensual se guarda con el alta (el servicio de registro
        // persiste la entidad entera) y se generan sus meses.
        if (member.RecurringFeeTypeId.HasValue)
        {
            await recurring.EnsureChargesAsync(today, ct);
        }

        // Alta con invitación marcada: el socio recibe el aviso para entrar.
        // Si no se puede invitar (sin base URL, por ejemplo), el alta queda
        // igualmente hecha; la invitación se puede reenviar desde la ficha.
        if (Input.SendInvitation)
        {
            await invitations.InviteAsync(member.Id, ct);
        }

        return RedirectToPage("Details", new { id = member.Id });
    }

    private async Task<List<FeeType>> MonthlyTypesAsync(CancellationToken ct) =>
        await db.FeeTypes.AsNoTracking()
            .Where(t => t.IsActive && t.Kind == FeeKind.Periodic && t.Period == FeePeriod.Monthly)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);
}
