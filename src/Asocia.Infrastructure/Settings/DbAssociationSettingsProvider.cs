using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Infrastructure.Settings;

// Versión real del proveedor: lee la fila Id = 1 de la base de datos.
// Singleton (lo exige el proveedor de cultura de RequestLocalizationOptions),
// así que no inyecta AsociaDbContext: abre un scope en cada lectura.
// Guarda el resultado en caché y la invalida al guardar. Si la fila no
// existe, la crea con los valores por defecto.
public sealed class DbAssociationSettingsProvider(IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider timeProvider)
    : IAssociationSettingsProvider
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private AssociationSettings? _cached;

    public async Task<AssociationSettings> GetAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_cached is not null)
            {
                return Clone(_cached);
            }

            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var settings = await db.AssociationSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == 1, ct);
            if (settings is null)
            {
                settings = new AssociationSettings
                {
                    Id = 1,
                    Name = "Asocia",
                    DefaultCulture = NormalizeCulture(configuration["Asocia:DefaultCulture"]),
                    TimeZoneId = "Europe/Madrid",
                    UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                };
                db.AssociationSettings.Add(settings);
                await db.SaveChangesAsync(ct);
            }

            _cached = Clone(settings);
            return Clone(settings);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Invalidate()
    {
        _gate.Wait();
        try
        {
            _cached = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    internal static string NormalizeCulture(string? culture) =>
        string.Equals(culture, "ca", StringComparison.Ordinal) ? "ca" : "es";

    private static AssociationSettings Clone(AssociationSettings source) =>
        new()
        {
            Id = source.Id,
            Name = source.Name,
            ShortName = source.ShortName,
            TaxId = source.TaxId,
            ContactEmail = source.ContactEmail,
            LogoFileName = source.LogoFileName,
            EntityKind = source.EntityKind,
            DefaultCulture = source.DefaultCulture,
            TimeZoneId = source.TimeZoneId,
            AnonymizeAfterYears = source.AnonymizeAfterYears,
            PrivacyNotice = source.PrivacyNotice,
            PublicHomeEnabled = source.PublicHomeEnabled,
            PublicPresentationEs = source.PublicPresentationEs,
            PublicPresentationCa = source.PublicPresentationCa,
            PublicPhone = source.PublicPhone,
            PublicAddress = source.PublicAddress,
            UpdatedAtUtc = source.UpdatedAtUtc,
        };
}
