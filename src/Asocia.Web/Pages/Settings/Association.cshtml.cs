using System.ComponentModel.DataAnnotations;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Pages.Settings;

[Authorize(Policy = Policies.Admin)]
public sealed class AssociationModel(
    AsociaDbContext db,
    IAssociationSettingsProvider provider,
    IOptions<AsociaOptions> options,
    TimeProvider timeProvider,
    IStringLocalizer<SettingsText> localizer) : PageModel
{
    public IStringLocalizer<SettingsText> L => localizer;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public IFormFile? Logo { get; set; }

    public List<TimeZoneOption> TimeZones { get; private set; } = [];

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

    public sealed record TimeZoneOption(string Id, string DisplayName);

    public async Task OnGetAsync(CancellationToken ct)
    {
        var settings = await provider.GetAsync(ct);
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
        TimeZones = BuildTimeZones();
        HasLogo = settings.LogoFileName is not null;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        TimeZones = BuildTimeZones();
        byte[]? logoBytes = null;
        string? logoContentType = null;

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
                logoBytes = buffer.ToArray();
                logoContentType = AssociationLogo.DetectContentType(Logo.FileName, logoBytes);
                if (logoContentType is null)
                {
                    logoBytes = null;
                    ModelState.AddModelError(nameof(Logo), localizer["Association_Logo_InvalidType"]);
                }
            }
        }

        ValidateInput();

        var current = await provider.GetAsync(ct);
        HasLogo = current.LogoFileName is not null;

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var settings = await db.AssociationSettings.FindAsync([1], ct);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1 };
            db.AssociationSettings.Add(settings);
        }

        settings.Name = Input.Name.Trim();
        settings.ShortName = string.IsNullOrWhiteSpace(Input.ShortName) ? null : Input.ShortName.Trim();
        settings.TaxId = string.IsNullOrWhiteSpace(Input.TaxId) ? null : Input.TaxId.Trim();
        settings.ContactEmail = string.IsNullOrWhiteSpace(Input.ContactEmail) ? null : Input.ContactEmail.Trim();
        settings.DefaultCulture = Input.DefaultCulture;
        settings.TimeZoneId = Input.TimeZoneId;
        settings.AnonymizeAfterYears = Input.AnonymizeAfterYears;
        settings.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        if (logoBytes is not null && logoContentType is not null)
        {
            var fileName = $"logo-{Guid.NewGuid():N}{AssociationLogo.ExtensionForContentType(logoContentType)}";
            var uploads = Path.Combine(options.Value.DataPath, "uploads");
            Directory.CreateDirectory(uploads);
            await System.IO.File.WriteAllBytesAsync(Path.Combine(uploads, fileName), logoBytes, ct);
            var previous = settings.LogoFileName;
            settings.LogoFileName = fileName;
            await db.SaveChangesAsync(ct);
            DeleteQuietly(uploads, previous);
        }
        else
        {
            await db.SaveChangesAsync(ct);
        }

        provider.Invalidate();
        Saved = true;
        return RedirectToPage();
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

    // Europe/Madrid siempre es elegible y sale la primera, aunque el sistema
    // (por ejemplo Windows) no la traiga en su lista.
    internal static List<TimeZoneOption> BuildTimeZones()
    {
        const string Pinned = "Europe/Madrid";
        var zones = TimeZoneInfo.GetSystemTimeZones();
        var list = new List<TimeZoneOption>(zones.Count + 1)
        {
            zones.FirstOrDefault(z => z.Id == Pinned) is { } madrid
                ? new TimeZoneOption(madrid.Id, madrid.DisplayName)
                : new TimeZoneOption(Pinned, Pinned),
        };
        foreach (var zone in zones)
        {
            if (zone.Id != Pinned)
            {
                list.Add(new TimeZoneOption(zone.Id, zone.DisplayName));
            }
        }

        return list;
    }

    private static void DeleteQuietly(string directory, string? fileName)
    {
        if (string.IsNullOrEmpty(fileName) || fileName != Path.GetFileName(fileName))
        {
            return;
        }

        try
        {
            System.IO.File.Delete(Path.Combine(directory, fileName));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
