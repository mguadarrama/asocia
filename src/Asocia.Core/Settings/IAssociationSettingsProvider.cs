namespace Asocia.Core.Settings;

public interface IAssociationSettingsProvider
{
    Task<AssociationSettings> GetAsync(CancellationToken ct = default);

    void Invalidate();
}
