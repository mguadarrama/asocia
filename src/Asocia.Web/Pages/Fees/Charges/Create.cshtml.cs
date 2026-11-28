using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Cuota suelta para un socio: cuotas de ingreso y extraordinarias.
[Authorize(Policy = Policies.Treasury)]
public sealed class CreateModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    LocalTime clock,
    IFeeChargeService charges,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    [BindProperty]
    public int? MemberId { get; set; }

    [BindProperty]
    public int? FeeTypeId { get; set; }

    [BindProperty]
    public string? AmountText { get; set; }

    [BindProperty]
    public DateOnly? DueDate { get; set; }

    [BindProperty]
    public string? Concept { get; set; }

    public IStringLocalizer<FeesText> L => localizer;

    public List<MemberItem> Members { get; private set; } = [];

    public List<FeeType> FeeTypes { get; private set; } = [];

    public sealed record MemberItem(int Id, int? MemberNumber, string FullName);

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadAsync(ct);
        DueDate ??= DateOnly.FromDateTime(clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var member = MemberId.HasValue
            ? await db.Members.FirstOrDefaultAsync(
                m => m.Id == MemberId.Value && !m.IsSystemAccount, ct)
            : null;
        if (member is null)
        {
            ModelState.AddModelError(nameof(MemberId), localizer["Val_SelectMember"]);
        }

        var feeType = FeeTypeId.HasValue
            ? await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == FeeTypeId.Value, ct)
            : null;
        if (feeType is null || feeType.Kind == FeeKind.Periodic)
        {
            ModelState.AddModelError(nameof(FeeTypeId), localizer["Val_SelectType"]);
        }

        if (!MoneyText.TryParse(AmountText, out var amount))
        {
            ModelState.AddModelError(
                nameof(AmountText),
                string.IsNullOrWhiteSpace(AmountText)
                    ? localizer["Validation_AmountRequired"]
                    : localizer["Validation_AmountInvalid"]);
        }
        else if (amount <= 0)
        {
            ModelState.AddModelError(nameof(AmountText), localizer["Validation_AmountPositive"]);
        }
        else if (MoneyText.DecimalPlaces(amount) > 2)
        {
            ModelState.AddModelError(nameof(AmountText), localizer["Validation_AmountDecimals"]);
        }

        if (DueDate is null)
        {
            ModelState.AddModelError(nameof(DueDate), localizer["Val_Required"]);
        }

        var concept = Concept?.Trim() ?? "";
        if (concept.Length == 0)
        {
            ModelState.AddModelError(nameof(Concept), localizer["Val_Required"]);
        }
        else if (concept.Length > 200)
        {
            ModelState.AddModelError(nameof(Concept), localizer["Validation_ConceptTooLong"]);
        }

        if (!ModelState.IsValid || member is null || feeType is null || DueDate is null)
        {
            await LoadAsync(ct);
            return Page();
        }

        var charge = await charges.CreateSingleAsync(
            member.Id, feeType.Id, amount, DueDate.Value, concept, ct);

        return RedirectToPage("Details", new { id = charge.Id });
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .OrderBy(m => m.MemberNumber)
            .Select(m => new MemberItem(m.Id, m.MemberNumber, m.FirstName + " " + m.LastName))
            .ToListAsync(ct);

        FeeTypes = await db.FeeTypes
            .AsNoTracking()
            .Where(t => t.Kind != FeeKind.Periodic && t.IsActive)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);
    }
}
