using Asocia.Core.Settings;
using Microsoft.Extensions.Configuration;

namespace Asocia.Infrastructure.Settings;

// Stub de la tarea 001: devuelve valores por defecto construidos desde
// la configuracion. La tarea 010 lo sustituye por la version real,
// que lee la fila de AssociationSettings de la base de datos.
public sealed class DefaultAssociationSettingsProvider(IConfiguration configuration) : IAssociationSettingsProvider
{
    public Task<AssociationSettings> GetAsync(CancellationToken ct = default)
    {
        var settings = new AssociationSettings
        {
            Id = 1,
            Name = configuration["Asocia:Name"] ?? "Asocia",
            DefaultCulture = configuration["Asocia:DefaultCulture"] ?? "es",
            TimeZoneId = "Europe/Madrid",
            UpdatedAtUtc = DateTime.UtcNow,
        };
        return Task.FromResult(settings);
    }

    public void Invalidate()
    {
    }
}
