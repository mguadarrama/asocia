using System;
using Asocia.Core.Email;
using Asocia.Core.Fees;

namespace Asocia.Core.Members;

// Datos propios del socio para el derecho de acceso y portabilidad (RGPD).
// Los records solo llevan lo que le pertenece a el: de quien hizo un cambio
// en su historial se guardan los roles, nunca el nombre ni el id.

public sealed record MemberDataProfile(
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
    MemberDataCapital? Capital);

// Un movimiento de capital social tal como lo ve el socio (sin el id de
// quien lo apunto, que es de otra persona).
public sealed record MemberDataCapitalEntry(
    DateOnly EntryDate,
    decimal Amount,
    string? Concept);

// El capital social del socio con su saldo. Null cuando la entidad no es
// una cooperativa o es una cuenta tecnica.
public sealed record MemberDataCapital(
    decimal Balance,
    IReadOnlyList<MemberDataCapitalEntry> Entries);

// Un pago tal como lo ve el socio: sin el id de quien lo apunto ni la
// transaccion del banco, que son datos internos de otras personas.
public sealed record MemberDataPayment(
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    string? Notes);

public sealed record MemberDataCharge(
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
    IReadOnlyList<MemberDataPayment> Payments);

public sealed record MemberDataHistory(
    MemberHistoryKind Kind,
    DateTime OccurredAtUtc,
    IReadOnlyList<AppRole> ByRoles,
    string? Details);

// Un email enviado al socio, sin el cuerpo: fecha, asunto y estado.
public sealed record MemberDataEmail(
    DateTime CreatedAtUtc,
    DateTime? SentAtUtc,
    string Subject,
    OutboxStatus Status);

public sealed record MemberDataExport(
    DateTime GeneratedAtUtc,
    MemberDataProfile Member,
    IReadOnlyList<MemberDataCharge> FeeCharges,
    IReadOnlyList<MemberDataHistory> History,
    IReadOnlyList<MemberDataEmail> Emails);

// Lecturas de "Mis datos". El id siempre sale de la sesion, nunca de la
// peticion: nadie puede pedir los datos de otra persona.
public interface IMemberDataExportService
{
    // Ficha propia, tambien para cuentas tecnicas (sin numero de socio).
    // Null si el socio ya no existe.
    Task<MemberDataProfile?> GetProfileAsync(int memberId, CancellationToken ct = default);

    // Todo lo anterior mas cuotas con sus pagos, historial y emails.
    // Null si el socio ya no existe.
    Task<MemberDataExport?> ExportAsync(int memberId, CancellationToken ct = default);
}
