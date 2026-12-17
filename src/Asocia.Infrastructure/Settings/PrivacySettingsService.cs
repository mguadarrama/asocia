using System.Globalization;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Settings;

// Ajustes → Privacidad: aviso propio, lista de exsocios que ya han superado
// el plazo de conservación y anonimización con confirmación escrita. La
// página deja de usar AsociaDbContext; la API usará lo mismo.
//
// La consulta de candidatos repite a propósito el criterio de
// Pages/Settings/PrivacyCandidates (no se puede referenciar Web desde
// Infrastructure) y un test de Members fija que las dos reglas coincidan.
public sealed class PrivacySettingsService(
    AsociaDbContext db,
    IAssociationSettingsProvider provider,
    IMemberAnonymizer anonymizer,
    TimeProvider timeProvider) : IPrivacySettingsService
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

    public async Task SaveNoticeAsync(
        PrivacyNoticeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var notice = string.IsNullOrWhiteSpace(command.PrivacyNotice)
            ? null
            : command.PrivacyNotice.Trim();
        if (notice is { Length: > PrivacyRules.NoticeMaxLength })
        {
            throw new PrivacySettingsException(PrivacySettingsErrorCode.NoticeTooLong);
        }

        var settings = await db.AssociationSettings.FindAsync([1], ct);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1 };
            db.AssociationSettings.Add(settings);
        }

        settings.PrivacyNotice = notice;
        settings.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        provider.Invalidate();
    }

    public async Task<int> AnonymizeAsync(
        PrivacyAnonymizeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var member = await db.Members
            .AsNoTracking()
            .Where(m => m.Id == command.MemberId)
            .Select(m => new { m.MemberNumber })
            .FirstOrDefaultAsync(ct)
            ?? throw new PrivacySettingsException(PrivacySettingsErrorCode.MemberNotFound);

        var expected = member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
        if (!string.Equals(
            (command.Confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            throw new PrivacySettingsException(
                PrivacySettingsErrorCode.ConfirmationMismatch, expected);
        }

        // Esta pantalla solo anonimiza exsocios que ya han superado el plazo
        // de conservación: nunca se adelanta la anonimización.
        await anonymizer.AnonymizeAsync(
            command.MemberId, command.AdminMemberId, atMemberRequest: false, ct);
        return 1;
    }

    public async Task<int> AnonymizeAllAsync(
        PrivacyAnonymizeAllCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var association = await provider.GetAsync(ct);
        var candidates = await LoadCandidatesAsync(
            association.AnonymizeAfterYears, await TodayAsync(ct), ct);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var expected = candidates.Count.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals(
            (command.Confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            throw new PrivacySettingsException(
                PrivacySettingsErrorCode.ConfirmationMismatch, expected);
        }

        return await anonymizer.AnonymizeManyAsync(
            candidates.Select(c => c.MemberId).ToList(), command.AdminMemberId, ct);
    }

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
