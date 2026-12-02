using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

[Authorize(Policy = Policies.Secretary)]
public sealed class CreateModel(
    IMemberDirectoryService directory,
    IMemberEnrollmentService enrollment,
    IStringLocalizer<MembersText> text) : PageModel
{
    [BindProperty]
    public MemberFormInput Input { get; set; } = new();

    public List<MemberFeeTypeOption> MonthlyFeeTypes { get; private set; } = [];

    public IStringLocalizer<MembersText> Text => text;

    public async Task OnGetAsync(CancellationToken ct)
    {
        var form = await directory.GetCreateFormAsync(ct);
        Input.MemberNumber = form.NextMemberNumber;
        Input.JoinedOn = form.Today;
        MonthlyFeeTypes = [.. form.MonthlyFeeTypes];
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var form = await directory.GetCreateFormAsync(ct);
        MonthlyFeeTypes = [.. form.MonthlyFeeTypes];
        MemberFormValidator.Validate(Input, form.Today, text, ModelState);
        MemberFormValidator.ValidateRecurringFee(
            Input, MonthlyFeeTypes.Select(t => t.Id).ToList(), text, ModelState);
        if (!ModelState.IsValid)
        {
            return Page();
        }

        Member member;
        try
        {
            member = await enrollment.RegisterAsync(
                new MemberRegistrationCommand(Input.ToMember(), Input.SendInvitation), ct);
        }
        catch (MemberValidationException ex)
        {
            MemberFormValidator.AddServiceErrors(ex, "Input.", text, ModelState);
            return Page();
        }

        return RedirectToPage("Details", new { id = member.Id });
    }
}
