namespace Asocia.Core.Settings;

// Puerto de salida de la fila única de ajustes (Id = 1) para los casos de
// uso que la modifican. Las lecturas pasan por IAssociationSettingsProvider,
// que tiene caché; este repositorio devuelve la entidad con seguimiento para
// guardarla con IUnitOfWork.
public interface IAssociationSettingsRepository
{
    // La fila de ajustes con seguimiento, o null si todavía no existe.
    Task<AssociationSettings?> FindAsync(CancellationToken ct = default);

    // Añade la fila (se guarda con IUnitOfWork.SaveChangesAsync).
    void Add(AssociationSettings settings);
}
