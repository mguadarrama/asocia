using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Capital social de los socios (modulo de cooperativas). Cada movimiento es
// una aportacion (importe positivo) o una devolucion (negativo); el saldo es
// la suma y nunca puede quedar negativo. Toda escritura deja rastro en el
// historial del socio y se hace dentro de una transaccion para que dos
// tesoreros a la vez no salten la regla del saldo.
public sealed class CapitalContributionService(
    AsociaDbContext db,
    IAssociationSettingsProvider settings,
    TimeProvider time) : ICapitalContributionService
{
    private const int MaxConceptLength = 500;

    public async Task<bool> IsEnabledAsync(CancellationToken ct = default) =>
        (await settings.GetAsync(ct)).EntityKind == EntityKind.Cooperative;

    public async Task<MemberCapital?> GetMemberCapitalAsync(
        int memberId, CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);

        if (!await IsRealMemberAsync(memberId, ct))
        {
            return null;
        }

        var entries = await db.CapitalContributions
            .AsNoTracking()
            .Where(c => c.MemberId == memberId)
            .OrderByDescending(c => c.EntryDate)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);

        var names = await ActorNamesAsync(entries, ct);

        return new MemberCapital(
            memberId,
            entries.Sum(e => e.Amount),
            [.. entries.Select(e => ToEntry(e, names))]);
    }

    public async Task<CapitalOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);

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

    public async Task<CapitalEntry> AddAsync(
        CapitalEntryCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entryDate = command.EntryDate;
        var amount = ValidateAmount(command.Amount);
        var concept = ValidateConcept(command.Concept);

        await EnsureEnabledAsync(ct);
        await EnsureRealMemberAsync(command.MemberId, ct);

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        if (await BalanceAsync(command.MemberId, ct) + amount < 0)
        {
            throw new CapitalContributionException(CapitalErrorCode.NegativeBalance);
        }

        var entry = new CapitalContribution
        {
            MemberId = command.MemberId,
            EntryDate = entryDate,
            Amount = amount,
            Concept = concept,
            RecordedByMemberId = command.RecordedByMemberId,
            CreatedAtUtc = now,
        };
        db.CapitalContributions.Add(entry);
        db.MemberHistoryEntries.Add(History(
            command.MemberId, command.RecordedByMemberId, now, MemberHistoryKind.CapitalAdded, entry));

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ToEntry(entry, await ActorNamesAsync([entry], ct));
    }

    public async Task<CapitalEntry> UpdateAsync(
        int memberId,
        int contributionId,
        CapitalEntryCommand command,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entryDate = command.EntryDate;
        var amount = ValidateAmount(command.Amount);
        var concept = ValidateConcept(command.Concept);

        await EnsureEnabledAsync(ct);
        await EnsureRealMemberAsync(memberId, ct);

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var entry = await db.CapitalContributions
            .FirstOrDefaultAsync(c => c.Id == contributionId && c.MemberId == memberId, ct)
            ?? throw new CapitalContributionException(CapitalErrorCode.ContributionNotFound);

        var balance = await BalanceAsync(memberId, ct) - entry.Amount + amount;
        if (balance < 0)
        {
            throw new CapitalContributionException(CapitalErrorCode.NegativeBalance);
        }

        entry.EntryDate = entryDate;
        entry.Amount = amount;
        entry.Concept = concept;
        db.MemberHistoryEntries.Add(History(
            memberId,
            command.RecordedByMemberId,
            now,
            MemberHistoryKind.CapitalUpdated,
            entry));

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ToEntry(entry, await ActorNamesAsync([entry], ct));
    }

    public async Task DeleteAsync(
        int memberId, int contributionId, int? recordedByMemberId, CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);
        await EnsureRealMemberAsync(memberId, ct);

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var entry = await db.CapitalContributions
            .FirstOrDefaultAsync(c => c.Id == contributionId && c.MemberId == memberId, ct)
            ?? throw new CapitalContributionException(CapitalErrorCode.ContributionNotFound);

        if (await BalanceAsync(memberId, ct) - entry.Amount < 0)
        {
            throw new CapitalContributionException(CapitalErrorCode.NegativeBalance);
        }

        db.CapitalContributions.Remove(entry);
        db.MemberHistoryEntries.Add(History(
            memberId, recordedByMemberId, now, MemberHistoryKind.CapitalRemoved, entry));

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task EnsureEnabledAsync(CancellationToken ct)
    {
        if (!await IsEnabledAsync(ct))
        {
            throw new CapitalContributionException(CapitalErrorCode.Disabled);
        }
    }

    private async Task<bool> IsRealMemberAsync(int memberId, CancellationToken ct) =>
        await db.Members.AsNoTracking().OnlyRealMembers().AnyAsync(m => m.Id == memberId, ct);

    private async Task EnsureRealMemberAsync(int memberId, CancellationToken ct)
    {
        if (!await IsRealMemberAsync(memberId, ct))
        {
            throw new CapitalContributionException(CapitalErrorCode.MemberNotFound);
        }
    }

    private async Task<decimal> BalanceAsync(int memberId, CancellationToken ct) =>
        await db.CapitalContributions
            .Where(c => c.MemberId == memberId)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;

    // Quien apunto cada movimiento, resuelto al leer. La ficha enseña el
    // nombre, nunca el id suelto.
    private async Task<IReadOnlyDictionary<int, string>> ActorNamesAsync(
        IReadOnlyCollection<CapitalContribution> entries, CancellationToken ct)
    {
        var actorIds = entries
            .Where(e => e.RecordedByMemberId.HasValue)
            .Select(e => e.RecordedByMemberId!.Value)
            .Distinct()
            .ToList();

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

    private static CapitalEntry ToEntry(
        CapitalContribution entry, IReadOnlyDictionary<int, string> actorNames) =>
        new(
            entry.Id,
            entry.EntryDate,
            entry.Amount,
            entry.Concept,
            entry.RecordedByMemberId,
            entry.RecordedByMemberId is { } actorId
                && actorNames.TryGetValue(actorId, out var name)
                    ? name
                    : null,
            entry.CreatedAtUtc);

    private static MemberHistoryEntry History(
        int memberId,
        int? byMemberId,
        DateTime now,
        MemberHistoryKind kind,
        CapitalContribution entry) =>
        new()
        {
            MemberId = memberId,
            OccurredAtUtc = now,
            Kind = kind,
            ByMemberId = byMemberId,
            // Fecha (ISO) e importe del movimiento; el historial ya guarda
            // fechas en ISO en otras entradas (LeaveUpdated, Rejoined).
            Details = string.Create(
                CultureInfo.InvariantCulture,
                $"{entry.EntryDate:yyyy-MM-dd}; {entry.Amount:0.00}"),
        };

    private static decimal ValidateAmount(decimal amount)
    {
        if (amount == 0m)
        {
            throw new CapitalContributionException(CapitalErrorCode.AmountZero);
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            throw new CapitalContributionException(CapitalErrorCode.AmountDecimals);
        }

        return amount;
    }

    private static string? ValidateConcept(string? concept)
    {
        var trimmed = string.IsNullOrWhiteSpace(concept) ? null : concept.Trim();
        if (trimmed is { Length: > MaxConceptLength })
        {
            throw new CapitalContributionException(CapitalErrorCode.ConceptTooLong);
        }

        return trimmed;
    }
}
