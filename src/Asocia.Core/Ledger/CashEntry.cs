using Asocia.Core.Fees;

namespace Asocia.Core.Ledger;

// Apunte de la caja de efectivo. El importe es positivo para las entradas y
// negativo para las salidas: nunca vale 0. Si FeePaymentId tiene valor, el
// apunte es el cobro de una cuota en efectivo y su importe y su fecha no se
// editan: se borra el apunte (y con el, el pago).
public sealed class CashEntry
{
    public int Id { get; set; }

    public int CashAccountId { get; set; }

    public DateOnly Date { get; set; }

    public string Description { get; set; } = "";

    public decimal Amount { get; set; }

    public int? CategoryId { get; set; }

    public int? FeePaymentId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public int? CreatedByMemberId { get; set; }

    public DateTime? UpdatedAtUtc { get; set; }

    public CashAccount? CashAccount { get; set; }

    public LedgerCategory? Category { get; set; }

    public FeePayment? FeePayment { get; set; }
}
