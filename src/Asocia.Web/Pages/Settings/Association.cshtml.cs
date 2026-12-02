using System.ComponentModel.DataAnnotations;
using Asocia.Core.Settings;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Settings;

[Authorize(Policy = Policies.Admin)]
public sealed class AssociationModel(
    IAssociationSettingsService settingsService,
    IStringLocalizer<SettingsText> localizer) : PageModel
{
    public IStringLocalizer<SettingsText> L => localizer;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public IFormFile? Logo { get; set; }

    public IReadOnlyList<TimeZoneOption> TimeZones { get; private set; } = [];

    public bool HasLogo { get; private set; }

    [TempData]
    public bool Saved { get; set; }

    public sealed class InputModel
    {
        public string Name { get; set; } = "";

        public string? ShortName { get; set; }

        public string? TaxId { get; set; }

        public string? ContactEmail { get; set; }

        public string DefaultCulture { get; set; } = "es";

        public string TimeZoneId { get; set; } = "Europe/Madrid";

        // Años de conservación antes de proponer la anonimización de un
        // exsocio. Vacío = plazo desactivado.
        public int? AnonymizeAfterYears { get; set; }
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var settings = await settingsService.GetAsync(ct);
        Input = new InputModel
        {
            Name = settings.Name,
            ShortName = settings.ShortName,
            TaxId = settings.TaxId,
            ContactEmail = settings.ContactEmail,
            DefaultCulture = settings.DefaultCulture,
            TimeZoneId = settings.TimeZoneId,
            AnonymizeAfterYears = settings.AnonymizeAfterYears,
        };
        TimeZones = settings.TimeZones;
        HasLogo = settings.HasLogo;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        TimeZones = AssociationTimeZones.List();
        AssociationLogoUpload? logo = null;

        if (Logo is not null)
        {
            if (Logo.Length == 0 || Logo.Length > AssociationLogo.MaxBytes)
            {
                ModelState.AddModelError(nameof(Logo), localizer["Association_Logo_TooBig"]);
            }
            else
            {
                using var buffer = new MemoryStream();
                await Logo.CopyToAsync(buffer, ct);
                var content = buffer.ToArray();
                if (AssociationLogo.DetectContentType(Logo.FileName, content) is null)
                {
                    ModelState.AddModelError(nameof(Logo), localizer["Association_Logo_InvalidType"]);
                }
                else
                {
                    logo = new AssociationLogoUpload(content, Logo.FileName);
                }
            }
        }

        ValidateInput();

        var current = await settingsService.GetAsync(ct);
        HasLogo = current.HasLogo;

        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            await settingsService.SaveAsync(
                new AssociationSettingsUpdateCommand(
                    Input.Name,
                    Input.ShortName,
                    Input.TaxId,
                    Input.ContactEmail,
                    Input.DefaultCulture,
                    Input.TimeZoneId,
                    Input.AnonymizeAfterYears,
                    logo),
                ct);
        }
        catch (AssociationSettingsException ex)
        {
            AddServiceError(ex.Code);
            return Page();
        }

        Saved = true;
        return RedirectToPage();
    }

    private void AddServiceError(AssociationSettingsErrorCode code)
    {
        switch (code)
        {
            case AssociationSettingsErrorCode.NameRequired:
                SetError("Input.Name", localizer["Validation_Required", localizer["Association_Name"]]);
                break;
            case AssociationSettingsErrorCode.NameTooLong:
                SetError("Input.Name", localizer["Validation_MaxLength", localizer["Association_Name"], 200]);
                break;
            case AssociationSettingsErrorCode.ShortNameTooLong:
                SetError("Input.ShortName", localizer["Validation_MaxLength", localizer["Association_ShortName"], 50]);
                break;
            case AssociationSettingsErrorCode.TaxIdTooLong:
                SetError("Input.TaxId", localizer["Validation_MaxLength", localizer["Association_TaxId"], 20]);
                break;
            case AssociationSettingsErrorCode.ContactEmailTooLong:
                SetError("Input.ContactEmail", localizer["Validation_MaxLength", localizer["Association_ContactEmail"], 200]);
                break;
            case AssociationSettingsErrorCode.ContactEmailInvalid:
                SetError("Input.ContactEmail", localizer["Validation_Email", localizer["Association_ContactEmail"]]);
                break;
            case AssociationSettingsErrorCode.CultureInvalid:
                SetError("Input.DefaultCulture", localizer["Validation_Culture"]);
                break;
            case AssociationSettingsErrorCode.TimeZoneInvalid:
                SetError("Input.TimeZoneId", localizer["Validation_TimeZone"]);
                break;
            case AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid:
                SetError("Input.AnonymizeAfterYears", localizer["Association_AnonymizeAfterYears_Invalid"]);
                break;
            case AssociationSettingsErrorCode.LogoTooBig:
                SetError(nameof(Logo), localizer["Association_Logo_TooBig"]);
                break;
            case AssociationSettingsErrorCode.LogoInvalidType:
                SetError(nameof(Logo), localizer["Association_Logo_InvalidType"]);
                break;
        }
    }

    private void ValidateInput()
    {
        CheckText(Input.Name, required: true, maxLength: 200, localizer["Association_Name"]);
        CheckText(Input.ShortName, required: false, maxLength: 50, localizer["Association_ShortName"]);
        CheckText(Input.TaxId, required: false, maxLength: 20, localizer["Association_TaxId"]);

        if (!string.IsNullOrWhiteSpace(Input.ContactEmail))
        {
            var email = localizer["Association_ContactEmail"];
            if (Input.ContactEmail.Trim().Length > 200)
            {
                SetError("Input.ContactEmail", localizer["Validation_MaxLength", email, 200]);
            }
            else if (!new EmailAddressAttribute().IsValid(Input.ContactEmail.Trim()))
            {
                SetError("Input.ContactEmail", localizer["Validation_Email", email]);
            }
        }

        if (!string.Equals(Input.DefaultCulture, "es", StringComparison.Ordinal)
            && !string.Equals(Input.DefaultCulture, "ca", StringComparison.Ordinal))
        {
            SetError("Input.DefaultCulture", localizer["Validation_Culture"]);
        }

        if (!TimeZones.Any(z => string.Equals(z.Id, Input.TimeZoneId, StringComparison.Ordinal)))
        {
            SetError("Input.TimeZoneId", localizer["Validation_TimeZone"]);
        }

        if (Input.AnonymizeAfterYears is { } years && (years < 1 || years > 100))
        {
            SetError("Input.AnonymizeAfterYears", localizer["Association_AnonymizeAfterYears_Invalid"]);
        }
    }

    // Sustituye cualquier error previo de la clave (por ejemplo el [Required]
    // implícito en inglés de los string no anulables) por el mensaje
    // localizado. Todos los textos de la interfaz salen de los .resx.
    private void SetError(string key, LocalizedString message)
    {
        if (ModelState.TryGetValue(key, out var entry))
        {
            entry.Errors.Clear();
        }

        ModelState.AddModelError(key, message);
    }

    private void CheckText(string? value, bool required, int maxLength, LocalizedString field)
    {
        var key = $"Input.{field.Name.Replace("Association_", "", StringComparison.Ordinal)}";
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
            {
                SetError(key, localizer["Validation_Required", field]);
            }

            return;
        }

        if (value.Trim().Length > maxLength)
        {
            SetError(key, localizer["Validation_MaxLength", field, maxLength]);
        }
    }
}
