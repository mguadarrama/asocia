namespace Asocia.Core.Banking.Reconciliation;

// Cada forma en que una conciliación puede fallar. La página traduce cada
// código a BankingText: los mensajes de las excepciones están en castellano
// en el código y nunca se enseñan al usuario (en catalán saldrían en
// castellano).
public enum ReconciliationErrorCode
{
    TransactionNotFound,
    TransactionAlreadyReviewed,
    TransactionNotIncome,
    MemberNotFound,
    NoChargesGiven,
    ChargeNotFound,
    ChargeOfAnotherMember,
    ChargeCancelled,
    ChargeAlreadyPaid,
    ChargesExceedAmount,

    // El movimiento ya tiene categoria del libro de caja: deshacer la
    // conciliacion lo dejaria con categoria y sin revisar.
    AlreadyCategorized,
}

// Error de validación de una conciliación. Extiende InvalidOperationException
// para que «operación no válida» siga capturándolo donde no hace falta el
// detalle; la página lo distingue por Code para traducirlo. No se comparan
// mensajes: el código es el contrato.
public sealed class ReconciliationException(ReconciliationErrorCode code, string message)
    : InvalidOperationException(message)
{
    public ReconciliationErrorCode Code { get; } = code;
}
