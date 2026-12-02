using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Secretary)]
public sealed class EditModel(
    IMemberDirectoryService directory,
    IMemberEnrollmentService enrollment,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public MemberFormInput Input { get; set; } = new();

    public string MemberName { get; private set; } = "";

    public List<MemberFeeTypeOption> MonthlyFeeTypes { get; private set; } = [];

    // El email es la llave del login: si la ficha tiene algun cargo, solo
    // un Admin puede cambiarlo. El secretario sigue editando el resto.
    public bool CanEditEmail { get; private set; } = true;

    public IStringLocalizer<MembersText> Text => text;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var form = await directory.GetEditFormAsync(id, IsAdmin(), ct);
        if (form is null)
        {
            // Las cuentas técnicas se administran en Ajustes → Roles.
            return NotFound();
        }

        ApplyFormData(form);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken ct)
    {
        var form = await directory.GetEditFormAsync(id, IsAdmin(), ct);
        if (form is null)
        {
            // Las cuentas técnicas se administran en Ajustes → Roles.
            return NotFound();
        }

        // En el POST no se pisa Input: ya trae los valores del formulario.
        ApplyPageData(form);
        MemberFormValidator.Validate(Input, form.Today, text, ModelState);
        MemberFormValidator.ValidateRecurringFee(
            Input, MonthlyFeeTypes.Select(t => t.Id).ToList(), text, ModelState);
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            // El flag sale de la sesión, no del formulario: el servicio
            // vuelve a comprobarlo porque el POST se puede manipular.
            await enrollment.UpdateRegistrationAsync(
                new MemberUpdateCommand(id, Input.ToMember(), Input.SendInvitation, IsAdmin()),
                ct);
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

        return RedirectToPage("Details", new { id });
    }

    private void ApplyPageData(MemberEditForm form)
    {
        MemberName = form.Member.FullName;
        CanEditEmail = form.CanEditEmail;
        MonthlyFeeTypes = [.. form.MonthlyFeeTypes];
    }

    private void ApplyFormData(MemberEditForm form)
    {
        ApplyPageData(form);
        Input = new MemberFormInput
        {
            MemberNumber = form.Member.MemberNumber ?? 0,
            FirstName = form.Member.FirstName,
            LastName = form.Member.LastName,
            Email = form.Member.Email,
            Phone = form.Member.Phone,
            NationalId = form.Member.NationalId,
            Alias = form.Member.Alias,
            CoHolderName = form.Member.CoHolderName,
            JoinedOn = form.Member.JoinedOn,
            RecurringFeeTypeId = form.Member.RecurringFeeTypeId,
            RecurringFeeAmountText = form.Member.RecurringFeeAmount.HasValue
                ? Pages.Fees.MoneyText.Format(form.Member.RecurringFeeAmount.Value)
                : null,
            RecurringFeeAmount = form.Member.RecurringFeeAmount,
        };
    }

    private bool IsAdmin() => User.IsInRole(nameof(AppRole.Admin));
}
