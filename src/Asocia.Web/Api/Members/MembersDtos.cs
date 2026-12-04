using Asocia.Core.Members;

namespace Asocia.Web.Api.Members;

// DTOs del modulo de socios. Nunca se devuelve una entidad de EF: el
// contrato con React cambia a proposito cuando cambia el modelo.

// Ficha resumida: la fila de la lista y la cabecera de todas las pantallas.
public sealed record MemberSummaryResponse(
    int Id,
    int? MemberNumber,
    string FirstName,
    string LastName,
    string FullName,
    string? Email,
    string? Phone,
    string? NationalId,
    string? Alias,
    string? CoHolderName,
    DateOnly JoinedOn,
    DateOnly? LeftOn,
    LeaveReason? LeaveReason,
    bool IsActive,
    int? RecurringFeeTypeId,
    string? RecurringFeeTypeName,
    decimal? RecurringFeeAmount,
    decimal? EffectiveRecurringFeeAmount,
    DateTime? InvitedAtUtc,
    DateTime? LastLoginAtUtc,
    DateTime? AnonymizedAtUtc);

// Lista paginada. Status viaja con el mismo vocabulario que el filtro de la
// pagina: active, left, all, never o noemail.
public sealed record MemberListResponse(
    IReadOnlyList<MemberSummaryResponse> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages,
    string Status,
    // El capital social solo existe en las cooperativas: la lista lo pide
    // solo cuando esta activo.
    bool CapitalEnabled);

public sealed record MemberFeeTypeOptionResponse(int Id, string Name);

public sealed record MemberCreateFormResponse(
    int NextMemberNumber,
    DateOnly Today,
    IReadOnlyList<MemberFeeTypeOptionResponse> MonthlyFeeTypes);

public sealed record MemberEditFormResponse(
    MemberSummaryResponse Member,
    bool CanEditEmail,
    DateOnly Today,
    IReadOnlyList<MemberFeeTypeOptionResponse> MonthlyFeeTypes);

public sealed record MemberLeaveFormResponse(
    MemberSummaryResponse Member,
    DateOnly DefaultLeftOn,
    int ChargesToCancel);

public sealed record MemberRejoinFormResponse(MemberSummaryResponse Member, DateOnly Today);

// Lo que pide la ficha para decidir que acciones enseña. CanAnonymize y
// CanConvertToSystemAccount ya tienen en cuenta el rol de quien pide.
// HasBoardRole dice si la ficha tiene algun cargo de la Junta (para enseñar
// «Cambiar email»).
public sealed record MemberDetailsResponse(
    MemberSummaryResponse Member,
    bool IsAnonymized,
    bool CanAnonymize,
    bool RequiresSuppressionRequest,
    bool HasPendingCharges,
    bool RetentionElapsed,
    bool CanConvertToSystemAccount,
    bool HasBoardRole,
    string InvitationStatus,
    DateTime? InvitationStatusAtUtc,
    // Solo las cooperativas tienen capital social.
    bool CapitalEnabled);

public sealed record MemberHistoryEntryResponse(
    MemberHistoryKind Kind,
    DateTime OccurredAtUtc,
    int? ByMemberId,
    string? ActorName,
    string? Details);

public sealed record MemberHistoryResponse(IReadOnlyList<MemberHistoryEntryResponse> Items);

// Alta y edicion comparten campos: los mismos del formulario de la pagina.
// El importe de la cuota va como numero JSON (MoneyRules lo revalida).
public sealed record MemberInput(
    int MemberNumber,
    string? FirstName,
    string? LastName,
    string? Email,
    string? Phone,
    string? NationalId,
    string? Alias,
    string? CoHolderName,
    DateOnly JoinedOn,
    int? RecurringFeeTypeId,
    decimal? RecurringFeeAmount,
    bool SendInvitation)
{
    public Member ToMember() => new()
    {
        MemberNumber = MemberNumber,
        FirstName = FirstName?.Trim() ?? "",
        LastName = LastName?.Trim() ?? "",
        Email = Email,
        Phone = Phone,
        NationalId = NationalId,
        Alias = Alias,
        CoHolderName = CoHolderName,
        JoinedOn = JoinedOn,
        RecurringFeeTypeId = RecurringFeeTypeId,
        RecurringFeeAmount = RecurringFeeAmount,
    };
}

// Cuerpo del cambio de email aislado. El servicio revalida el formato, la
// unicidad y la regla del cargo (EmailRequiresBoard).
public sealed record MemberEmailRequest(string? Email);

// Cuerpo del alta y la edición (ver MemberInput).

// Los dos formularios de baja (dar de baja y corregirla) llevan los mismos
// campos. Null se valida en el endpoint: la pagina marca el campo requerido.
public sealed record MemberLeaveRequest(DateOnly? LeftOn, LeaveReason? LeaveReason);

public sealed record MemberRejoinRequest(DateOnly? JoinedOn);

// Confirmation es el numero de socio escrito a mano y atMemberRequest la
// marca del derecho de supresion. El servicio los vuelve a comprobar.
public sealed record MemberAnonymizeRequest(string? Confirmation, bool AtMemberRequest);

public sealed record MemberInvitationResponse(bool Sent);

public sealed record MemberInvitationsResponse(int Sent);

// Cuerpo multipart de la vista previa. El endpoint lo lee a mano (para cortar
// el tamaño antes de leerlo); esta clase existe solo para que OpenAPI y el
// cliente generado describan el formulario.
public sealed class MemberImportRequest
{
    public IFormFile File { get; set; } = null!;
}

public sealed record MemberImportValidRowResponse(
    int LineNumber,
    int MemberNumber,
    string FirstName,
    string LastName,
    string? Email,
    string? Alias);

public sealed record MemberImportViolationResponse(string Field, string Code);

public sealed record MemberImportErrorRowResponse(
    int LineNumber,
    IReadOnlyList<string> Values,
    IReadOnlyList<MemberImportViolationResponse> Errors);

// Token para confirmar la vista previa sin volver a subir el fichero y sin
// fiarse de lo que mande el cliente.
public sealed record MemberImportPreviewResponse(
    IReadOnlyList<MemberImportValidRowResponse> ValidRows,
    IReadOnlyList<MemberImportErrorRowResponse> ErrorRows,
    IReadOnlyList<string> IgnoredColumns,
    string Token);

public sealed record MemberImportCommitResponse(int Imported, int Skipped);
