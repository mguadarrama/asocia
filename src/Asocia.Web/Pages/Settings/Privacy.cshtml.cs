using System.Globalization;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Settings;

// Ajustes → Privacidad: texto del aviso y lista de exsocios que ya han
// superado el plazo de conservación. Nada se anonimiza automáticamente:
// cada fila (o todas) exige la confirmación escrita del número.
[Authorize(Policy = Policies.Admin)]
public sealed class PrivacyModel(
    IPrivacySettingsService privacy,
    ICurrentMember current,
    IStringLocalizer<SettingsText> localizer) : PageModel
{
    public IStringLocalizer<SettingsText> L => localizer;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public IReadOnlyList<PrivacyCandidate> Candidates { get; private set; } = [];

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

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostSaveNoticeAsync(CancellationToken ct)
    {
        try
        {
            await privacy.SaveNoticeAsync(new PrivacyNoticeCommand(Input.PrivacyNotice), ct);
        }
        catch (PrivacySettingsException ex)
            when (ex.Code == PrivacySettingsErrorCode.NoticeTooLong)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(
                "Input.PrivacyNotice",
                string.Format(localizer["Privacy_Notice_TooLong"], PrivacyRules.NoticeMaxLength));
            return Page();
        }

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

        try
        {
            // Esta lista solo muestra exsocios que ya han superado el plazo
            // de conservación: nunca se adelanta la anonimización.
            await privacy.AnonymizeAsync(
                new PrivacyAnonymizeCommand(id, adminId.Value, confirmation), ct);
        }
        catch (PrivacySettingsException ex)
        {
            if (ex.Code == PrivacySettingsErrorCode.MemberNotFound)
            {
                return NotFound();
            }

            await LoadAsync(ct);
            ModelState.AddModelError(
                nameof(confirmation),
                string.Format(localizer["Privacy_ConfirmMismatch"], ex.Expected));
            return Page();
        }
        catch (MemberAnonymizationException ex)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(
                nameof(confirmation), AnonymizationErrorText(ex.Error, id));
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

        int count;
        try
        {
            count = await privacy.AnonymizeAllAsync(
                new PrivacyAnonymizeAllCommand(adminId.Value, confirmation), ct);
        }
        catch (PrivacySettingsException ex)
            when (ex.Code == PrivacySettingsErrorCode.ConfirmationMismatch)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(
                nameof(confirmation),
                string.Format(localizer["Privacy_ConfirmMismatch"], ex.Expected));
            return Page();
        }
        catch (MemberAnonymizationException ex)
        {
            await LoadAsync(ct);
            ModelState.AddModelError(
                nameof(confirmation), AnonymizationErrorText(ex.Error));
            return Page();
        }

        if (count == 0)
        {
            return RedirectToPage();
        }

        StatusMessage = string.Format(localizer["Privacy_Anonymized"], count);
        return RedirectToPage();
    }

    private string AnonymizationErrorText(
        MemberAnonymizationError error, int? memberId = null)
    {
        if (error == MemberAnonymizationError.NumberMismatch)
        {
            var expected = Candidates
                .FirstOrDefault(c => c.MemberId == memberId)
                ?.MemberNumber
                ?.ToString(CultureInfo.InvariantCulture) ?? "";
            return string.Format(localizer["Privacy_ConfirmMismatch"], expected);
        }

        return error switch
        {
            MemberAnonymizationError.NotLeft => localizer["Anonymize_Error_NotLeft"],
            MemberAnonymizationError.AlreadyAnonymized => localizer["Anonymize_Error_Already"],
            MemberAnonymizationError.NotAMember => localizer["Anonymize_Error_NotAMember"],
            MemberAnonymizationError.RetentionNotElapsed => localizer["Anonymize_Error_Retention"],
            _ => localizer["Anonymize_Error_Admin"],
        };
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var page = await privacy.GetAsync(ct);
        AnonymizeAfterYears = page.AnonymizeAfterYears;
        if (HttpMethods.IsGet(Request.Method))
        {
            Input.PrivacyNotice = page.PrivacyNotice;
        }

        Candidates = page.Candidates;
    }
}
