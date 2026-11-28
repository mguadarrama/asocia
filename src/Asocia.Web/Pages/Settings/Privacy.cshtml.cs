using System.Globalization;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Settings;

// Ajustes → Privacidad: texto del aviso y lista de exsocios que ya han
// superado el plazo de conservación. Nada se anonimiza automáticamente:
// cada fila (o todas) exige la confirmación escrita del número.
[Authorize(Policy = Policies.Admin)]
public sealed class PrivacyModel(
    AsociaDbContext db,
    IAssociationSettingsProvider provider,
    IMemberAnonymizer anonymizer,
    ICurrentMember current,
    TimeProvider timeProvider,
    IStringLocalizer<SettingsText> localizer) : PageModel
{
    public const int NoticeMaxLength = 20000;

    public IStringLocalizer<SettingsText> L => localizer;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public List<CandidateRow> Candidates { get; private set; } = [];

    public int? AnonymizeAfterYears { get; private set; }

    public bool RetentionConfigured => AnonymizeAfterYears is > 0;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public sealed class InputModel
    {
        public string? PrivacyNotice { get; set; }
    }

    public sealed record CandidateRow(Member Member, bool HasPendingCharges);

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostSaveNoticeAsync(CancellationToken ct)
    {
        if ((Input.PrivacyNotice ?? "").Length > NoticeMaxLength)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(
                "Input.PrivacyNotice",
                string.Format(localizer["Privacy_Notice_TooLong"], NoticeMaxLength));
            return Page();
        }

        var settings = await db.AssociationSettings.FindAsync([1], ct);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1 };
            db.AssociationSettings.Add(settings);
        }

        settings.PrivacyNotice = string.IsNullOrWhiteSpace(Input.PrivacyNotice)
            ? null
            : Input.PrivacyNotice.Trim();
        settings.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        provider.Invalidate();

        StatusMessage = localizer["Privacy_Notice_Saved"];
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAnonymizeAsync(
        int id, string? confirmation, CancellationToken ct)
    {
        var adminId = current.MemberId;
        if (adminId is null)
        {
            return Challenge();
        }

        var member = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        if (member is null)
        {
            return NotFound();
        }

        var expected = member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
        if (!string.Equals((confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            await LoadAsync(ct);
            ModelState.AddModelError(
                nameof(confirmation),
                string.Format(localizer["Privacy_ConfirmMismatch"], expected));
            return Page();
        }

        try
        {
            // Esta lista solo muestra exsocios que ya han superado el plazo
            // de conservación: nunca se adelanta la anonimización.
            await anonymizer.AnonymizeAsync(id, adminId.Value, atMemberRequest: false, ct);
        }
        catch (MemberAnonymizationException ex)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(nameof(confirmation), AnonymizationErrorText(ex.Error));
            return Page();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        StatusMessage = string.Format(localizer["Privacy_Anonymized"], 1);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAnonymizeAllAsync(
        string? confirmation, CancellationToken ct)
    {
        var adminId = current.MemberId;
        if (adminId is null)
        {
            return Challenge();
        }

        await LoadAsync(ct);
        if (Candidates.Count == 0)
        {
            return RedirectToPage();
        }

        var expected = Candidates.Count.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals((confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            ModelState.AddModelError(
                nameof(confirmation),
                string.Format(localizer["Privacy_ConfirmMismatch"], expected));
            return Page();
        }

        try
        {
            var count = await anonymizer.AnonymizeManyAsync(
                Candidates.Select(c => c.Member.Id).ToList(), adminId.Value, ct);
            StatusMessage = string.Format(localizer["Privacy_Anonymized"], count);
        }
        catch (MemberAnonymizationException ex)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(nameof(confirmation), AnonymizationErrorText(ex.Error));
            return Page();
        }

        return RedirectToPage();
    }

    private string AnonymizationErrorText(MemberAnonymizationError error) => error switch
    {
        MemberAnonymizationError.NotLeft => localizer["Anonymize_Error_NotLeft"],
        MemberAnonymizationError.AlreadyAnonymized => localizer["Anonymize_Error_Already"],
        MemberAnonymizationError.NotAMember => localizer["Anonymize_Error_NotAMember"],
        MemberAnonymizationError.RetentionNotElapsed => localizer["Anonymize_Error_Retention"],
        _ => localizer["Anonymize_Error_Admin"],
    };

    private async Task LoadAsync(CancellationToken ct)
    {
        var association = await provider.GetAsync(ct);
        AnonymizeAfterYears = association.AnonymizeAfterYears;
        if (HttpMethods.IsGet(Request.Method))
        {
            Input.PrivacyNotice = association.PrivacyNotice;
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var members = await PrivacyCandidates.LoadAsync(db, AnonymizeAfterYears, today, ct);
        var ids = members.Select(m => m.Id).ToList();
        var withDebt = ids.Count == 0
            ? new HashSet<int>()
            : (await db.FeeCharges
                .AsNoTracking()
                .Where(c => ids.Contains(c.MemberId)
                    && c.CancelledAtUtc == null
                    && (c.Payments.Sum(p => (decimal?)p.Amount) ?? 0m) < c.Amount)
                .Select(c => c.MemberId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet();

        Candidates = members
            .Select(m => new CandidateRow(m, withDebt.Contains(m.Id)))
            .ToList();
    }
}
