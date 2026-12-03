using Asocia.Core.Members;

namespace Asocia.Web.Api.Members;

// Traduccion de los records de lectura del servicio a los DTOs de la API.
// Vive en un solo sitio para que la lista, la ficha y los formularios
// devuelvan exactamente los mismos campos.
internal static class MemberDtoMapper
{
    public static MemberSummaryResponse ToResponse(MemberSummary member) => new(
        member.Id,
        member.MemberNumber,
        member.FirstName,
        member.LastName,
        member.FullName,
        member.Email,
        member.Phone,
        member.NationalId,
        member.Alias,
        member.CoHolderName,
        member.JoinedOn,
        member.LeftOn,
        member.LeaveReason,
        member.IsActive,
        member.RecurringFeeTypeId,
        member.RecurringFeeTypeName,
        member.RecurringFeeAmount,
        member.EffectiveRecurringFeeAmount,
        member.InvitedAtUtc,
        member.LastLoginAtUtc,
        member.AnonymizedAtUtc);

    public static MemberFeeTypeOptionResponse ToResponse(MemberFeeTypeOption option) =>
        new(option.Id, option.Name);

    public static IReadOnlyList<MemberFeeTypeOptionResponse> ToResponse(
        IReadOnlyList<MemberFeeTypeOption> options) =>
        [.. options.Select(ToResponse)];

    public static MemberHistoryEntryResponse ToResponse(
        MemberHistoryItem item, IReadOnlyDictionary<int, string> actorNames) => new(
        item.Kind,
        item.OccurredAtUtc,
        item.ByMemberId,
        item.ByMemberId is { } id && actorNames.TryGetValue(id, out var name) ? name : null,
        item.Details);

    // Estado del filtro con el vocabulario de la pagina (active, left...) y
    // no con el nombre del enum, que no es parte del contrato.
    public static string ToFilter(MemberListStatus status) => status switch
    {
        MemberListStatus.Left => "left",
        MemberListStatus.All => "all",
        MemberListStatus.NeverLoggedIn => "never",
        MemberListStatus.NoEmail => "noemail",
        _ => "active",
    };
}
