using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;

namespace Asocia.Infrastructure.Settings;

public sealed class EfAssociationSettingsRepository(AsociaDbContext db)
    : IAssociationSettingsRepository
{
    public async Task<AssociationSettings?> FindAsync(CancellationToken ct = default) =>
        await db.AssociationSettings.FindAsync([1], ct);

    public void Add(AssociationSettings settings) => db.AssociationSettings.Add(settings);
}
