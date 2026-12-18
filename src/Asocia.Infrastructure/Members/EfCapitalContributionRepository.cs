using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

public sealed class EfCapitalContributionRepository(AsociaDbContext db) : ICapitalContributionRepository
{
    public Task<CapitalContribution?> FindAsync(
        int memberId, int contributionId, CancellationToken ct = default) =>
        db.CapitalContributions
            .FirstOrDefaultAsync(c => c.Id == contributionId && c.MemberId == memberId, ct);

    public async Task<decimal> GetBalanceAsync(int memberId, CancellationToken ct = default) =>
        await db.CapitalContributions
            .Where(c => c.MemberId == memberId)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;

    public void Add(CapitalContribution contribution) => db.CapitalContributions.Add(contribution);

    public void Remove(CapitalContribution contribution) => db.CapitalContributions.Remove(contribution);
}
