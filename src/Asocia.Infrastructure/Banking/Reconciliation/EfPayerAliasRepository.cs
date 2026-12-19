using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking.Reconciliation;

// IPayerAliasRepository sobre el AsociaDbContext del scope.
public sealed class EfPayerAliasRepository(AsociaDbContext db) : IPayerAliasRepository
{
    public Task<bool> ExistsAsync(int memberId, string text, CancellationToken ct = default) =>
        db.MemberPayerAliases.AnyAsync(a => a.MemberId == memberId && a.Text == text, ct);

    public Task<MemberPayerAlias?> FindAsync(int memberId, string text, CancellationToken ct = default) =>
        db.MemberPayerAliases.FirstOrDefaultAsync(a => a.MemberId == memberId && a.Text == text, ct);

    public void Add(MemberPayerAlias alias) => db.MemberPayerAliases.Add(alias);

    public void Remove(MemberPayerAlias alias) => db.MemberPayerAliases.Remove(alias);
}
