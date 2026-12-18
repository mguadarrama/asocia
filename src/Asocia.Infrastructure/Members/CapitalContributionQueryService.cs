using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Lecturas del capital social con EF, sin pasar por repositorios.
public sealed class CapitalContributionQueryService(AsociaDbContext db) : ICapitalContributionQueryService
{
    public async Task<MemberCapital?> GetMemberCapitalAsync(
        int memberId, CancellationToken ct = default)
    {
        if (!await db.Members.AsNoTracking().OnlyRealMembers().AnyAsync(m => m.Id == memberId, ct))
        {
            return null;
        }

        var entries = await db.CapitalContributions
            .AsNoTracking()
            .Where(c => c.MemberId == memberId)
            .OrderByDescending(c => c.EntryDate)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);

        var names = await GetActorNamesAsync(CapitalEntryMapping.ActorIds(entries), ct);

        return new MemberCapital(
            memberId,
            entries.Sum(e => e.Amount),
            [.. entries.Select(e => CapitalEntryMapping.ToEntry(e, names))]);
    }

    public async Task<CapitalOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        var totals = await db.CapitalContributions
            .AsNoTracking()
            .GroupBy(c => c.MemberId)
            .Select(group => new { MemberId = group.Key, Balance = group.Sum(c => c.Amount) })
            .ToListAsync(ct);

        var memberIds = totals.Select(t => t.MemberId).ToList();
        var members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => memberIds.Contains(m.Id))
            .Select(m => new { m.Id, m.MemberNumber, m.FirstName, m.LastName })
            .ToListAsync(ct);

        var byId = members.ToDictionary(m => m.Id);
        var items = totals
            .Where(t => byId.ContainsKey(t.MemberId))
            .Select(t =>
            {
                var member = byId[t.MemberId];
                return new CapitalMemberBalance(
                    member.Id,
                    member.MemberNumber,
                    $"{member.FirstName} {member.LastName}".Trim(),
                    t.Balance);
            })
            .OrderBy(m => m.MemberNumber)
            .ThenBy(m => m.FullName, StringComparer.Ordinal)
            .ToList();

        return new CapitalOverview(items, items.Sum(i => i.Balance));
    }

    // Quien apunto cada movimiento, resuelto al leer. La ficha enseña el
    // nombre, nunca el id suelto.
    public async Task<IReadOnlyDictionary<int, string>> GetActorNamesAsync(
        IReadOnlyCollection<int> memberIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(memberIds);
        var actorIds = memberIds.Distinct().ToList();

        return actorIds.Count == 0
            ? new Dictionary<int, string>()
            : await db.Members
                .AsNoTracking()
                .Where(m => actorIds.Contains(m.Id))
                .Select(m => new { m.Id, m.FirstName, m.LastName })
                .ToDictionaryAsync(
                    m => m.Id,
                    m => $"{m.FirstName} {m.LastName}".Trim(),
                    ct);
    }
}
