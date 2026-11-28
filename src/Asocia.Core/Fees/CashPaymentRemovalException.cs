namespace Asocia.Core.Fees;

// Un pago cobrado en efectivo tiene su apunte de caja enlazado: borrarlo
// desde la ficha de la cuota dejaria el apunte sin pago (la clave foranea
// esta en Restrict). La via legitima es borrar el apunte desde Contabilidad
// → Caja, que quita las dos cosas en la misma transaccion. La ficha de la
// deuda traduce este tipo a FeesText sin comparar mensajes.
public sealed class CashPaymentRemovalException(int paymentId)
    : InvalidOperationException(
        $"El pago {paymentId} es un apunte de caja: bórralo desde Contabilidad → Caja.")
{
    public int PaymentId { get; } = paymentId;
}
