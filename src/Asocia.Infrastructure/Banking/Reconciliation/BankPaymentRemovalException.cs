namespace Asocia.Infrastructure.Banking.Reconciliation;

// Un pago que llegó por el banco no se puede borrar suelto: rompería la
// conciliación (el movimiento quedaría Matched sin pagos). La única vía
// legítima es deshacer la conciliación entera (UndoAsync), que quita todos
// los pagos del movimiento. La ficha de la deuda traduce este tipo a
// BankingText sin comparar mensajes.
public sealed class BankPaymentRemovalException(int paymentId, int bankTransactionId)
    : InvalidOperationException(
        $"El pago {paymentId} viene de la conciliación del movimiento {bankTransactionId} y no se puede eliminar suelto.")
{
    public int PaymentId { get; } = paymentId;

    public int BankTransactionId { get; } = bankTransactionId;
}
