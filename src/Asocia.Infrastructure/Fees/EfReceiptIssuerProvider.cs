using Asocia.Core.Fees;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// IReceiptIssuerProvider con el AsociaDbContext del scope: lee los ajustes
// dentro de la transacción de la emisión y sin crear la fila (no usa
// IAssociationSettingsProvider, que abre su propio contexto).
public sealed class EfReceiptIssuerProvider(AsociaDbContext db) : IReceiptIssuerProvider
{
    public async Task<ReceiptIssuer> GetAsync(DateTime issuedAtUtc, CancellationToken ct = default)
    {
        var settings = await db.AssociationSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == 1, ct);

        // El año del número es el de la fecha de emisión en la asociación
        // (Ajustes → zona horaria), no el de la fecha UTC. Si todavía no
        // hay fila de ajustes, la zona por defecto es la misma que ofrece
        // Ajustes (Europe/Madrid).
        var zone = AssociationTimeZone.Resolve(settings?.TimeZoneId ?? AssociationTimeZones.Pinned);
        var utcKind = DateTime.SpecifyKind(issuedAtUtc, DateTimeKind.Utc);
        var issuedOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcKind, zone));

        return new ReceiptIssuer(settings?.Name ?? "", settings?.TaxId, settings?.DefaultCulture, issuedOn);
    }
}
