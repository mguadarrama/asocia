namespace Asocia.Core.Fees;

// El pago supera lo pendiente de la deuda y no se marco allowOverpayment.
// Lleva los importes para poder mostrar el error en la interfaz.
public sealed class FeeOverpaymentException(decimal attempted, decimal pending)
    : InvalidOperationException(
        $"El pago de {attempted:0.00} € supera lo pendiente de la deuda ({pending:0.00} €).")
{
    public decimal Attempted { get; } = attempted;

    public decimal Pending { get; } = pending;
}
