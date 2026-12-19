using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// IInboxSenderDirectory sobre el AsociaDbContext del scope: una consulta sin
// seguimiento.
public sealed class EfInboxSenderDirectory(AsociaDbContext db) : IInboxSenderDirectory
{
    public async Task<IReadOnlyList<InboxSenderMember>> ListActiveMembersWithAnyRoleAsync(
        IReadOnlyCollection<AppRole> roles, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(roles);
        var wanted = roles.ToArray();

        return await db.Members
            .AsNoTracking()
            .Where(m => m.Email != null
                && m.LeftOn == null
                && m.Roles.Any(role => wanted.Contains(role.Role)))
            .Select(m => new InboxSenderMember(m.Id, m.Email))
            .ToListAsync(ct);
    }
}
