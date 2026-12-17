namespace Asocia.Core.Fees;

// Codigos de regla de cuotas y tipos de cuota. Cada codigo tiene su texto en
// los .resx del modulo; el servicio devuelve codigos y las paginas los
// traducen. Asi las reglas se prueban sin interfaz y en un solo idioma.
//
// Los errores de importe (positivo y dos decimales como mucho) siguen
// lanzando ArgumentException: son reglas de dinero compartidas con la caja y
// el banco, y ya habia tests que fijaban ese tipo. Ver FeeChargeService.
public enum FeeRuleCode
{
    // Cuotas (cargos)
    MemberNotFound,
    MemberSystemAccount,
    FeeTypeNotFound,
    FeeTypeMustNotBePeriodic,
    FeeTypeMustBePeriodic,
    ConceptRequired,
    ConceptTooLong,
    PeriodEndBeforeStart,
    ReasonRequired,
    ReasonTooLong,
    NotesTooLong,

    // Una cuota con algun pago no se anula: primero se quita el pago (a mano,
    // desde la caja o deshaciendo la conciliacion del banco).
    ChargeHasPayments,

    // Tipos de cuota
    TypeNotFound,
    TypeNameRequired,
    TypeNameTooLong,
    TypePeriodRequired,
    TypePeriodMustBeNone,
    TypeAmountPositive,
    TypeAmountTooManyDecimals,
    TypeDescriptionTooLong,
    TypeDueDayRange,
    TypeEarlyPaymentDaysRange,

    // Un tipo con cuotas no se borra: se desactiva.
    TypeHasCharges,

    // La asignacion masiva solo vale para un tipo mensual, periodico y activo.
    TypeNotMonthly,

    // Recibos: el motivo de anular un recibo a mano.
    ReceiptReasonRequired,
    ReceiptReasonTooLong,
}
