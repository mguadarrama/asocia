using Asocia.Core.Auth;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Auth;

// IMagicLinkTokenRepository sobre el AsociaDbContext del scope.
public sealed class EfMagicLinkTokenRepository(AsociaDbContext db) : IMagicLinkTokenRepository
{
    public Task<int> CountIssuedSinceAsync(int memberId, DateTime sinceUtc, CancellationToken ct = default) =>
        db.MagicLinkTokens.CountAsync(t => t.MemberId == memberId && t.CreatedAtUtc >= sinceUtc, ct);

    public Task<MagicLinkToken?> FindByHashWithMemberAsync(string tokenHash, CancellationToken ct = default) =>
        db.MagicLinkTokens
            .Include(t => t.Member)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

    // UPDATE condicional: dos POST simultáneos se serializan en el escritor
    // de SQLite y solo uno ve una fila afectada.
    public async Task<bool> TryMarkUsedAsync(int tokenId, DateTime usedAtUtc, CancellationToken ct = default) =>
        await db.MagicLinkTokens
            .Where(t => t.Id == tokenId && t.UsedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.UsedAtUtc, usedAtUtc), ct) == 1;

    public Task<int> DeleteExpiredBeforeAsync(DateTime limitUtc, CancellationToken ct = default) =>
        db.MagicLinkTokens.Where(t => t.ExpiresAtUtc < limitUtc).ExecuteDeleteAsync(ct);

    public void Add(MagicLinkToken token) => db.MagicLinkTokens.Add(token);
}
