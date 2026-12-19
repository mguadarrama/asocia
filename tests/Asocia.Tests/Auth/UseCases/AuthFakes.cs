using Asocia.Core.Auth;
using Asocia.Tests.Members.UseCases;

namespace Asocia.Tests.Auth.UseCases;

// IMagicLinkTokenRepository en memoria. Resuelve el socio de cada enlace con
// el FakeMemberRepository, como el Include del adaptador EF.
internal sealed class FakeMagicLinkTokenRepository(FakeMemberRepository members) : IMagicLinkTokenRepository
{
    private int _nextId = 1;

    public List<MagicLinkToken> Tokens { get; } = [];

    // Simula que otra petición ha consumido el enlace entre la lectura y el
    // UPDATE condicional.
    public bool LoseNextClaim { get; set; }

    public Task<int> CountIssuedSinceAsync(int memberId, DateTime sinceUtc, CancellationToken ct = default) =>
        Task.FromResult(Tokens.Count(t => t.MemberId == memberId && t.CreatedAtUtc >= sinceUtc));

    public Task<MagicLinkToken?> FindByHashWithMemberAsync(string tokenHash, CancellationToken ct = default)
    {
        var token = Tokens.FirstOrDefault(t => t.TokenHash == tokenHash);
        if (token is not null)
        {
            token.Member = members.Members.FirstOrDefault(m => m.Id == token.MemberId);
        }

        return Task.FromResult(token);
    }

    public Task<bool> TryMarkUsedAsync(int tokenId, DateTime usedAtUtc, CancellationToken ct = default)
    {
        if (LoseNextClaim)
        {
            LoseNextClaim = false;
            return Task.FromResult(false);
        }

        var token = Tokens.Single(t => t.Id == tokenId);
        if (token.UsedAtUtc is not null)
        {
            return Task.FromResult(false);
        }

        token.UsedAtUtc = usedAtUtc;
        return Task.FromResult(true);
    }

    public Task<int> DeleteExpiredBeforeAsync(DateTime limitUtc, CancellationToken ct = default) =>
        Task.FromResult(Tokens.RemoveAll(t => t.ExpiresAtUtc < limitUtc));

    public void Add(MagicLinkToken token)
    {
        token.Id = _nextId++;
        Tokens.Add(token);
    }
}
