using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Settings;

// Lecturas de Ajustes → Privacidad: plazo, aviso y exsocios que ya han
// superado el plazo de conservación, con proyecciones de EF.
//
// Un test de Members fija que este criterio de candidatos coincida con el
// de la anonimización (MemberRetention).
public sealed class PrivacySettingsQueryService(
    AsociaDbContext db,
    IAssociationSettingsProvider provider,
    TimeProvider timeProvider) : IPrivacySettingsQueryService
{
    public async Task<PrivacySettingsPage> GetAsync(CancellationToken ct = default)
    {
        var association = await provider.GetAsync(ct);
        var candidates = await LoadCandidatesAsync(
            association.AnonymizeAfterYears, await TodayAsync(ct), ct);
        return new PrivacySettingsPage(
            association.AnonymizeAfterYears, association.PrivacyNotice, candidates);
    }

    public async Task<int?> GetCandidateCountAsync(CancellationToken ct = default)
    {
        var association = await provider.GetAsync(ct);
        if (association.AnonymizeAfterYears is not { } years || years <= 0)
        {
            return null;
        }

        var cutoff = MemberRetention.Cutoff(await TodayAsync(ct), years);
        return await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .CountAsync(
                m => m.AnonymizedAtUtc == null
                    && m.LeftOn != null
                    && m.LeftOn < cutoff,
                ct);
    }

    public async Task<IReadOnlyList<PrivacyCandidate>> ListCandidatesAsync(
        CancellationToken ct = default)
    {
        var association = await provider.GetAsync(ct);
        return await LoadCandidatesAsync(
            association.AnonymizeAfterYears, await TodayAsync(ct), ct);
    }

    public Task<PrivacyAnonymizationTarget?> FindAnonymizationTargetAsync(
        int memberId, CancellationToken ct = default) =>
        db.Members
            .AsNoTracking()
            .Where(m => m.Id == memberId)
            .Select(m => new PrivacyAnonymizationTarget(m.Id, m.MemberNumber))
            .FirstOrDefaultAsync(ct);

    private Task<DateOnly> TodayAsync(CancellationToken ct) =>
        AssociationClock.TodayAsync(timeProvider, provider, ct);

    private async Task<IReadOnlyList<PrivacyCandidate>> LoadCandidatesAsync(
        int? years, DateOnly today, CancellationToken ct)
    {
        if (years is not { } value || value <= 0)
        {
            return [];
        }

        var cutoff = MemberRetention.Cutoff(today, value);
        var members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.AnonymizedAtUtc == null
                && m.LeftOn != null
                && m.LeftOn < cutoff)
            .OrderBy(m => m.LeftOn)
            .ThenBy(m => m.MemberNumber)
            .Select(m => new
            {
                m.Id,
                m.MemberNumber,
                m.FirstName,
                m.LastName,
                m.LeftOn,
            })
            .ToListAsync(ct);

        var ids = members.Select(m => m.Id).ToList();
        var withDebt = ids.Count == 0
            ? new HashSet<int>()
            : (await db.FeeCharges
                .AsNoTracking()
                .Where(c => ids.Contains(c.MemberId)
                    && c.CancelledAtUtc == null
                    && (c.Payments.Sum(p => (decimal?)p.Amount) ?? 0m) < c.Amount)
                .Select(c => c.MemberId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet();

        return members
            .Select(m => new PrivacyCandidate(
                m.Id,
                m.MemberNumber,
                $"{m.FirstName} {m.LastName}".Trim(),
                m.LeftOn,
                withDebt.Contains(m.Id)))
            .ToList();
    }
}
