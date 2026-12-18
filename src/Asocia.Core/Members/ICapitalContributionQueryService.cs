namespace Asocia.Core.Members;

// Lecturas del capital social (EF en Infrastructure). Las comprobaciones de
// «la entidad es cooperativa» las hace el caso de uso antes de llamar.
public interface ICapitalContributionQueryService
{
    // Movimientos (del más reciente al más antiguo) y saldo de un socio
    // real. Null si no existe o es una cuenta técnica.
    Task<MemberCapital?> GetMemberCapitalAsync(int memberId, CancellationToken ct = default);

    // Total por socio real con movimientos y total de la entidad.
    Task<CapitalOverview> GetOverviewAsync(CancellationToken ct = default);

    // Nombre visible de quien apuntó cada movimiento, por id de ficha.
    Task<IReadOnlyDictionary<int, string>> GetActorNamesAsync(
        IReadOnlyCollection<int> memberIds, CancellationToken ct = default);
}

// Paso de la entidad al registro que enseña la ficha, con el nombre de
// quien lo apuntó (nunca el id suelto).
public static class CapitalEntryMapping
{
    public static CapitalEntry ToEntry(
        CapitalContribution entry, IReadOnlyDictionary<int, string> actorNames)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(actorNames);

        return new(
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
    }

    public static IReadOnlyCollection<int> ActorIds(IEnumerable<CapitalContribution> entries) =>
        entries
            .Where(e => e.RecordedByMemberId.HasValue)
            .Select(e => e.RecordedByMemberId!.Value)
            .Distinct()
            .ToList();
}
