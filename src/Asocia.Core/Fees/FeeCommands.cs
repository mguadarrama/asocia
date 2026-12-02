namespace Asocia.Core.Fees;

// Comandos de las acciones del modulo de cuotas. La pagina recoge el
// formulario, construye el comando y llama al servicio; las reglas y la
// transaccion viven en el servicio. Los comandos no traen mensajes: los
// errores salen como FeeValidationException con su codigo.

// Alta o edicion de un tipo de cuota. DueDay y EarlyPaymentDays solo se
// guardan con periodo mensual; en los demas casos el servicio pone 10 y 5.
public sealed record FeeTypeCommand(
    string Name,
    FeeKind Kind,
    FeePeriod Period,
    decimal DefaultAmount,
    string? Description,
    int DueDay,
    int EarlyPaymentDays);

// Cuota suelta para un socio: ingreso y extraordinarias (nunca periodicas).
public sealed record FeeChargeCreateCommand(
    int MemberId,
    int FeeTypeId,
    decimal Amount,
    DateOnly DueDate,
    string Concept);

// Generacion de las cuotas de un periodo de un tipo periodico.
public sealed record FeeChargeGenerateCommand(
    int FeeTypeId,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    DateOnly DueDate,
    decimal Amount,
    string Concept);

// Pago registrado a mano. Los del banco reutilizan el mismo comando con
// BankTransactionId en la firma clasica de RecordPaymentAsync.
public sealed record FeePaymentCommand(
    int ChargeId,
    decimal Amount,
    DateOnly PaidOn,
    PaymentMethod Method,
    int? RecordedByMemberId = null,
    string? Notes = null,
    bool AllowOverpayment = false);

// Anulacion de una cuota con su motivo.
public sealed record FeeChargeCancelCommand(int ChargeId, string Reason);
