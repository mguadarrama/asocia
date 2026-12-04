namespace Asocia.Core.Members;

public enum MemberHistoryKind
{
    Joined,
    DataChanged,
    Left,
    Rejoined,
    RolesChanged,
    LeaveUpdated,
    Anonymized,

    // Anonimizado antes de que acabe el plazo de conservación porque el
    // exsocio ejerció su derecho de supresión. No lleva datos personales.
    AnonymizedAtRequest,

    // Capital social (cooperativas): alta, correccion y borrado de una
    // aportacion o devolucion del socio. Details lleva la fecha del
    // movimiento; quien lo hizo, ByMemberId.
    CapitalAdded,
    CapitalUpdated,
    CapitalRemoved,
}
