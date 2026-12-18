using System.Globalization;
using Asocia.Core.Common;
using Asocia.Core.Settings;

namespace Asocia.Core.Members;

// Capital social de los socios (modulo de cooperativas). Cada movimiento es
// una aportacion (importe positivo) o una devolucion (negativo); el saldo es
// la suma y nunca puede quedar negativo. Toda escritura deja rastro en el
// historial del socio y se hace dentro de una transaccion para que dos
// tesoreros a la vez no salten la regla del saldo. Las lecturas van por
// ICapitalContributionQueryService.
public sealed class CapitalContributionService(
    ICapitalContributionRepository contributions,
    IMemberRepository members,
    ICapitalContributionQueryService queries,
    IUnitOfWork unitOfWork,
    IAssociationSettingsProvider settings,
    TimeProvider time) : ICapitalContributionService
{
    public async Task<bool> IsEnabledAsync(CancellationToken ct = default) =>
        (await settings.GetAsync(ct)).EntityKind == EntityKind.Cooperative;

    public async Task<MemberCapital?> GetMemberCapitalAsync(
        int memberId, CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);
        return await queries.GetMemberCapitalAsync(memberId, ct);
    }

    public async Task<CapitalOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);
        return await queries.GetOverviewAsync(ct);
    }

    public async Task<CapitalEntry> AddAsync(
        CapitalEntryCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entryDate = command.EntryDate;
        var amount = CapitalContributionRules.ValidateAmount(command.Amount);
        var concept = CapitalContributionRules.ValidateConcept(command.Concept);

        await EnsureEnabledAsync(ct);
        await EnsureRealMemberAsync(command.MemberId, ct);

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        if (await contributions.GetBalanceAsync(command.MemberId, ct) + amount < 0)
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
        contributions.Add(entry);
        members.AddHistoryEntry(History(
            command.MemberId, command.RecordedByMemberId, now, MemberHistoryKind.CapitalAdded, entry));

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return await ToEntryAsync(entry, ct);
    }

    public async Task<CapitalEntry> UpdateAsync(
        int memberId,
        int contributionId,
        CapitalEntryCommand command,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var entryDate = command.EntryDate;
        var amount = CapitalContributionRules.ValidateAmount(command.Amount);
        var concept = CapitalContributionRules.ValidateConcept(command.Concept);

        await EnsureEnabledAsync(ct);
        await EnsureRealMemberAsync(memberId, ct);

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var entry = await contributions.FindAsync(memberId, contributionId, ct)
            ?? throw new CapitalContributionException(CapitalErrorCode.ContributionNotFound);

        var balance = await contributions.GetBalanceAsync(memberId, ct) - entry.Amount + amount;
        if (balance < 0)
        {
            throw new CapitalContributionException(CapitalErrorCode.NegativeBalance);
        }

        entry.EntryDate = entryDate;
        entry.Amount = amount;
        entry.Concept = concept;
        members.AddHistoryEntry(History(
            memberId,
            command.RecordedByMemberId,
            now,
            MemberHistoryKind.CapitalUpdated,
            entry));

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return await ToEntryAsync(entry, ct);
    }

    public async Task DeleteAsync(
        int memberId, int contributionId, int? recordedByMemberId, CancellationToken ct = default)
    {
        await EnsureEnabledAsync(ct);
        await EnsureRealMemberAsync(memberId, ct);

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var entry = await contributions.FindAsync(memberId, contributionId, ct)
            ?? throw new CapitalContributionException(CapitalErrorCode.ContributionNotFound);

        if (await contributions.GetBalanceAsync(memberId, ct) - entry.Amount < 0)
        {
            throw new CapitalContributionException(CapitalErrorCode.NegativeBalance);
        }

        contributions.Remove(entry);
        members.AddHistoryEntry(History(
            memberId, recordedByMemberId, now, MemberHistoryKind.CapitalRemoved, entry));

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task EnsureEnabledAsync(CancellationToken ct)
    {
        if (!await IsEnabledAsync(ct))
        {
            throw new CapitalContributionException(CapitalErrorCode.Disabled);
        }
    }

    private async Task EnsureRealMemberAsync(int memberId, CancellationToken ct)
    {
        if (!await members.IsRealMemberAsync(memberId, ct))
        {
            throw new CapitalContributionException(CapitalErrorCode.MemberNotFound);
        }
    }

    private async Task<CapitalEntry> ToEntryAsync(CapitalContribution entry, CancellationToken ct) =>
        CapitalEntryMapping.ToEntry(
            entry, await queries.GetActorNamesAsync(CapitalEntryMapping.ActorIds([entry]), ct));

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
}
