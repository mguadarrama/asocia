using System.ComponentModel.DataAnnotations;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Settings;

// Ajustes → Asociación: lectura con las zonas horarias y guardado completo
// (textos, cultura, plazo de conservación y logo). La página deja de usar
// AsociaDbContext; la API usará exactamente lo mismo.
public sealed class AssociationSettingsService(
    AsociaDbContext db,
    IAssociationSettingsProvider provider,
    IOptions<AsociaOptions> options,
    TimeProvider timeProvider) : IAssociationSettingsService
{
    public async Task<AssociationSettingsDetails> GetAsync(CancellationToken ct = default)
    {
        var settings = await provider.GetAsync(ct);
        return new AssociationSettingsDetails(
            settings.Name,
            settings.ShortName,
            settings.TaxId,
            settings.ContactEmail,
            settings.EntityKind,
            settings.DefaultCulture,
            settings.TimeZoneId,
            settings.AnonymizeAfterYears,
            settings.LogoFileName is not null,
            settings.PublicHomeEnabled,
            settings.PublicPresentationEs,
            settings.PublicPresentationCa,
            settings.PublicPhone,
            settings.PublicAddress,
            AssociationTimeZones.List());
    }

    public async Task SaveAsync(
        AssociationSettingsUpdateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = (command.Name ?? "").Trim();
        if (name.Length == 0)
        {
            throw Error(AssociationSettingsErrorCode.NameRequired);
        }

        if (name.Length > 200)
        {
            throw Error(AssociationSettingsErrorCode.NameTooLong);
        }

        var shortName = Optional(command.ShortName);
        if (shortName is { Length: > 50 })
        {
            throw Error(AssociationSettingsErrorCode.ShortNameTooLong);
        }

        var taxId = Optional(command.TaxId);
        if (taxId is { Length: > 20 })
        {
            throw Error(AssociationSettingsErrorCode.TaxIdTooLong);
        }

        var contactEmail = Optional(command.ContactEmail);
        if (contactEmail is { } email)
        {
            if (email.Length > 200)
            {
                throw Error(AssociationSettingsErrorCode.ContactEmailTooLong);
            }

            if (!new EmailAddressAttribute().IsValid(email))
            {
                throw Error(AssociationSettingsErrorCode.ContactEmailInvalid);
            }
        }

        var culture = command.DefaultCulture;
        if (!string.Equals(culture, "es", StringComparison.Ordinal)
            && !string.Equals(culture, "ca", StringComparison.Ordinal))
        {
            throw Error(AssociationSettingsErrorCode.CultureInvalid);
        }

        if (!AssociationTimeZones.Contains(command.TimeZoneId))
        {
            throw Error(AssociationSettingsErrorCode.TimeZoneInvalid);
        }

        // Null conserva el tipo actual; un valor fuera del enum se rechaza.
        if (command.EntityKind is { } entityKind
            && !Enum.IsDefined(entityKind))
        {
            throw Error(AssociationSettingsErrorCode.EntityKindInvalid);
        }

        if (command.AnonymizeAfterYears is { } years && (years < 1 || years > 100))
        {
            throw Error(AssociationSettingsErrorCode.AnonymizeAfterYearsInvalid);
        }

        // Null conserva el valor actual: el formulario de Asociación no
        // edita la portada. Una cadena vacía la borra.
        var presentationEs = Optional(command.PublicPresentationEs);
        var presentationCa = Optional(command.PublicPresentationCa);
        if (presentationEs is { Length: > PublicHomeRules.PresentationMaxLength }
            || presentationCa is { Length: > PublicHomeRules.PresentationMaxLength })
        {
            throw Error(AssociationSettingsErrorCode.PublicPresentationTooLong);
        }

        var publicPhone = Optional(command.PublicPhone);
        if (publicPhone is { Length: > PublicHomeRules.PhoneMaxLength })
        {
            throw Error(AssociationSettingsErrorCode.PublicPhoneTooLong);
        }

        var publicAddress = Optional(command.PublicAddress);
        if (publicAddress is { Length: > PublicHomeRules.AddressMaxLength })
        {
            throw Error(AssociationSettingsErrorCode.PublicAddressTooLong);
        }

        var logoContentType = ValidateLogo(command.Logo);

        var settings = await db.AssociationSettings.FindAsync([1], ct);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1 };
            db.AssociationSettings.Add(settings);
        }

        settings.Name = name;
        settings.ShortName = shortName;
        settings.TaxId = taxId;
        settings.ContactEmail = contactEmail;
        settings.EntityKind = command.EntityKind ?? settings.EntityKind;
        settings.DefaultCulture = culture!;
        settings.TimeZoneId = command.TimeZoneId!;
        settings.AnonymizeAfterYears = command.AnonymizeAfterYears;
        settings.PublicHomeEnabled = command.PublicHomeEnabled ?? settings.PublicHomeEnabled;
        if (command.PublicPresentationEs is not null)
        {
            settings.PublicPresentationEs = presentationEs;
        }

        if (command.PublicPresentationCa is not null)
        {
            settings.PublicPresentationCa = presentationCa;
        }

        if (command.PublicPhone is not null)
        {
            settings.PublicPhone = publicPhone;
        }

        if (command.PublicAddress is not null)
        {
            settings.PublicAddress = publicAddress;
        }

        settings.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;

        if (command.Logo is null)
        {
            await db.SaveChangesAsync(ct);
        }
        else
        {
            var fileName = $"logo-{Guid.NewGuid():N}{AssociationLogo.ExtensionForContentType(logoContentType!)}";
            var uploads = Path.Combine(options.Value.DataPath, "uploads");
            Directory.CreateDirectory(uploads);
            var path = Path.Combine(uploads, fileName);
            await System.IO.File.WriteAllBytesAsync(path, command.Logo.Content, ct);

            var previous = settings.LogoFileName;
            settings.LogoFileName = fileName;
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                // La base de datos no debe apuntar nunca a un fichero que no
                // existe: si falla el guardado, se retira el recién escrito.
                DeleteQuietly(uploads, fileName);
                throw;
            }

            DeleteQuietly(uploads, previous);
        }

        provider.Invalidate();
    }

    public async Task SaveLogoAsync(AssociationLogoUpload logo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(logo);

        var current = await provider.GetAsync(ct);
        await SaveAsync(
            new AssociationSettingsUpdateCommand(
                current.Name,
                current.ShortName,
                current.TaxId,
                current.ContactEmail,
                current.DefaultCulture,
                current.TimeZoneId,
                current.AnonymizeAfterYears,
                logo,
                current.EntityKind),
            ct);
    }

    private static string? Optional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? ValidateLogo(AssociationLogoUpload? logo)
    {
        if (logo is null)
        {
            return null;
        }

        if (logo.Content.Length == 0 || logo.Content.Length > AssociationLogo.MaxBytes)
        {
            throw Error(AssociationSettingsErrorCode.LogoTooBig);
        }

        return AssociationLogo.DetectContentType(logo.FileName, logo.Content)
            ?? throw Error(AssociationSettingsErrorCode.LogoInvalidType);
    }

    private static AssociationSettingsException Error(AssociationSettingsErrorCode code) => new(code);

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
