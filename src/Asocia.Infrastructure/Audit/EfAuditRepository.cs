using Asocia.Core.Audit;
using Asocia.Infrastructure.Persistence;

namespace Asocia.Infrastructure.Audit;

// IAuditRepository sobre el AsociaDbContext del scope.
public sealed class EfAuditRepository(AsociaDbContext db) : IAuditRepository
{
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);
}
