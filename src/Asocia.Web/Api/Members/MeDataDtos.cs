using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Web.Api.Members;

// Contrato de /api/v1/me/profile y /api/v1/me/export. El id nunca viaja en
// la peticion: sale de la sesion. Los nombres de los records son los que ve
// el cliente generado de React.

// Ficha propia. Una cuenta tecnica llega con memberNumber a null.
public sealed record MyDataMemberResponse(
    int Id,
    int? MemberNumber,
    string FirstName,
    string LastName,
    string? Alias,
    string? Email,
    string? Phone,
    string? NationalId,
    string? CoHolderName,
    string? Notes,
    string? PreferredCulture,
    DateOnly JoinedOn,
    DateOnly? LeftOn,
    LeaveReason? LeaveReason,
    IReadOnlyList<AppRole> Roles,
    DateTime? LastLoginAtUtc,
    bool IsSystemAccount,
    string? RecurringFeeTypeName,
    decimal? RecurringFeeAmount,
    MyDataCapitalResponse? Capital);

// Capital social propio (cooperativas). Null en una asociacion o en una
// cuenta tecnica.
public sealed record MyDataCapitalEntryResponse(
    DateOnly EntryDate,
    decimal Amount,
    string? Concept);

public sealed record MyDataCapitalResponse(
    decimal Balance,
    IReadOnlyList<MyDataCapitalEntryResponse> Entries);

// Lo que pinta la pantalla: la ficha y el email de contacto de la
// asociacion, que la nota de correccion necesita. El email de contacto no
// forma parte de la ficha del socio.
public sealed record MeProfileResponse(
    MyDataMemberResponse Member,
    string? AssociationContactEmail);

public sealed record MyDataPaymentResponse(
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    string? Notes);

public sealed record MyDataChargeResponse(
    int Id,
    string Concept,
    string FeeTypeName,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal Amount,
    DateOnly DueDate,
    FeeChargeStatus Status,
    decimal PendingAmount,
    DateTime? CancelledAtUtc,
    string? CancelReason,
    IReadOnlyList<MyDataPaymentResponse> Payments);

// De quien hizo el cambio solo se guardan sus roles, nunca el nombre.
public sealed record MyDataHistoryResponse(
    MemberHistoryKind Kind,
    DateTime OccurredAtUtc,
    IReadOnlyList<AppRole> ByRoles,
    string? Details);

// Sin el cuerpo del email: solo fecha, asunto y estado.
public sealed record MyDataEmailResponse(
    DateTime CreatedAtUtc,
    DateTime? SentAtUtc,
    string Subject,
    OutboxStatus Status);

// El fichero JSON de /api/v1/me/export. Lleva todo lo del perfil, sus
// cuotas con los pagos, su historial y los emails que se le han enviado.
public sealed record MyDataExportResponse(
    DateTime GeneratedAtUtc,
    MyDataMemberResponse Member,
    IReadOnlyList<MyDataChargeResponse> FeeCharges,
    IReadOnlyList<MyDataHistoryResponse> History,
    IReadOnlyList<MyDataEmailResponse> Emails);
