using Asocia.Core.Fees;

namespace Asocia.Web.Api.Fees;

// Contrato de /api/v1/fee-types, /api/v1/fee-charges y /api/v1/me/fees.
// Son DTOs de la API, nunca entidades de EF: si el modelo cambia, el
// contrato se toca aqui a proposito. Las fechas viajan como "yyyy-MM-dd"
// (DateOnly) y el dinero como numero JSON, sin textos formateados.

// --- Tipos de cuota -------------------------------------------------------

public sealed record FeeTypeSummaryResponse(
    int Id,
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount,
    bool IsActive);

public sealed record FeeTypeListResponse(
    IReadOnlyList<FeeTypeSummaryResponse> Items,
    int ActiveMembersWithoutFee);

// La ficha para editar: incluye la descripcion y los dias que no salen en
// la lista.
public sealed record FeeTypeResponse(
    int Id,
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount,
    string? Description,
    int DueDay,
    int EarlyPaymentDays);

// Alta y edicion. Los campos son nulables para poder distinguir "falta" de
// un valor por defecto del enum.
public sealed record FeeTypeRequest(
    string? Name,
    FeeKind? Kind,
    FeePeriod? Period,
    decimal? DefaultAmount,
    string? Description,
    int? DueDay,
    int? EarlyPaymentDays);

public sealed record FeeTypeAssignResponse(int Assigned, string FeeTypeName);

// --- Cuotas ---------------------------------------------------------------

public sealed record FeeTypeOptionResponse(
    int Id,
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount);

public sealed record FeeMemberOptionResponse(int Id, int? MemberNumber, string FullName);

public sealed record FeePaymentResponse(
    int Id,
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    int? BankTransactionId,
    string? Notes);

public sealed record FeeChargeResponse(
    int Id,
    int MemberId,
    int? MemberNumber,
    string MemberName,
    string FeeTypeName,
    string Concept,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal Amount,
    DateOnly DueDate,
    DateTime? CancelledAtUtc,
    string? CancelReason,
    decimal Paid,
    decimal Pending,
    FeeChargeStatus Status,
    bool Overdue,
    IReadOnlyList<FeePaymentResponse> Payments,
    ReceiptSummaryResponse? Receipt);

public sealed record FeeChargeTotalsResponse(
    int Count,
    decimal Amount,
    decimal Paid,
    decimal Pending);

public sealed record FeeChargeListResponse(
    string Status,
    IReadOnlyList<FeeTypeOptionResponse> FeeTypes,
    IReadOnlyList<FeeChargeResponse> Rows,
    FeeChargeTotalsResponse Totals);

// Datos del formulario de cuota suelta: socios activos y tipos que no son
// periodicos.
public sealed record FeeChargeCreateFormResponse(
    IReadOnlyList<FeeMemberOptionResponse> Members,
    IReadOnlyList<FeeTypeOptionResponse> FeeTypes);

public sealed record FeePeriodRangeResponse(DateOnly Start, DateOnly End);

// Datos del formulario de generacion. Los campos "suggested" son los
// valores iniciales que la pagina Razor pone en el formulario; React los
// usa igual y luego los cambia el tesorero.
public sealed record FeeChargeGenerateFormResponse(
    IReadOnlyList<FeeTypeOptionResponse> FeeTypes,
    FeeTypeOptionResponse? SelectedType,
    IReadOnlyList<FeePeriodRangeResponse> PeriodRanges,
    FeePeriodRangeResponse? SelectedRange,
    int Year,
    int CurrentYear,
    bool HasPreview,
    int ToCreate,
    int AlreadyExisted,
    string? SuggestedConcept,
    decimal? SuggestedAmount,
    DateOnly? SuggestedDueDate);

public sealed record FeeChargePaymentFormResponse(
    FeeChargeResponse Charge,
    decimal? SuggestedAmount,
    DateOnly Today);

public sealed record FeeChargeCreatedResponse(int Id);

public sealed record FeeChargeGenerationResponse(int Created, int AlreadyExisted);

// POST /api/v1/fee-charges/ensure-due: cuotas mensuales creadas en esta
// llamada (0 si ya estaban todas).
public sealed record FeeChargeEnsureDueResponse(int Created);

public sealed record MemberFeeChargesResponse(
    int MemberId,
    int? MemberNumber,
    string MemberName,
    IReadOnlyList<FeeChargeResponse> Rows,
    decimal TotalPending);

// --- Entradas -------------------------------------------------------------

public sealed record FeeChargeCreateRequest(
    int? MemberId,
    int? FeeTypeId,
    decimal? Amount,
    DateOnly? DueDate,
    string? Concept);

// El periodo se resuelve en el servidor a partir del tipo y de PeriodStart,
// igual que en la pagina de generacion: asi el cliente no puede inventarse
// un periodo que no existe.
public sealed record FeeChargeGenerateRequest(
    int? FeeTypeId,
    DateOnly? PeriodStart,
    decimal? Amount,
    DateOnly? DueDate,
    string? Concept);

public sealed record FeePaymentRequest(
    decimal? Amount,
    DateOnly? PaidOn,
    PaymentMethod? Method,
    string? Notes,
    bool AllowOverpayment);

public sealed record FeeChargeCancelRequest(string? Reason);

// --- Mis cuotas -----------------------------------------------------------

// Lo justo para la pantalla «Mis cuotas» de React: periodo, concepto,
// importes, estado y el id que usa como clave. Sin socio, sin tipo de cuota
// y sin los pagos (ni sus notas).
public sealed record MyFeeChargeResponse(
    int Id,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    string Concept,
    decimal Amount,
    DateOnly DueDate,
    decimal Paid,
    decimal Pending,
    FeeChargeStatus Status,
    bool Overdue,
    ReceiptSummaryResponse? Receipt);

public sealed record MyFeesResponse(
    IReadOnlyList<MyFeeChargeResponse> Rows,
    decimal TotalPending);

// --- Recibos --------------------------------------------------------------

// Resumen que acompaña a cada cuota en las listas: el recibo emitido o,
// si no lo hay, el último anulado. Null si la cuota no tiene recibo.
public sealed record ReceiptSummaryResponse(
    int Id,
    string Number,
    ReceiptStatus Status,
    DateTime IssuedAtUtc,
    DateTime? CancelledAtUtc,
    string? CancelReason,
    bool IsManualCancellation);

public sealed record ReceiptPaymentResponse(
    DateOnly PaidOn,
    PaymentMethod Method,
    decimal Amount);

// La copia de datos del recibo, tal como se emitió.
public sealed record ReceiptResponse(
    int Id,
    string Number,
    int FeeChargeId,
    int MemberId,
    ReceiptStatus Status,
    DateTime IssuedAtUtc,
    DateTime? CancelledAtUtc,
    string? CancelReason,
    bool IsManualCancellation,
    string Culture,
    string EntityName,
    string? EntityTaxId,
    string MemberName,
    int? MemberNumber,
    string? MemberTaxId,
    string Concept,
    DateOnly? PeriodStart,
    DateOnly? PeriodEnd,
    decimal Amount,
    IReadOnlyList<ReceiptPaymentResponse> Payments);

public sealed record ReceiptCancelRequest(string? Reason);

// POST /api/v1/fee-charges/emit-pending-receipts: recibos emitidos en
// esta llamada (0 si todas las cuotas pagadas ya tenían el suyo).
public sealed record ReceiptEmitPendingResponse(int Emitted);
