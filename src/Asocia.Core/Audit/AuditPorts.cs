namespace Asocia.Core.Audit;

// Puerto de salida del registro de auditoría. Lo implementa
// EfAuditRepository sobre el AsociaDbContext del scope; se guarda con
// IUnitOfWork.
public interface IAuditRepository
{
    void Add(AuditEntry entry);
}

// Puerto de lectura de Configuración → Registro. Lo implementa
// AuditQueryService con EF, con el nombre del actor resuelto al leer.
public interface IAuditQueryService
{
    // Página ya normalizada por quien llama: tamaño entre 1 y 200; la
    // página se ajusta al total.
    Task<AuditPage> ListAsync(int page, int pageSize, CancellationToken ct = default);
}
