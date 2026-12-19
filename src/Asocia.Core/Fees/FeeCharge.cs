namespace Asocia.Core.Fees;

// Deuda de un socio. Los métodos protegen sus invariantes con FeeRules; los
// que miran los pagos (Cancel, RecordPayment y RemovePayment) necesitan la
// colección Payments cargada: IFeeChargeRepository la carga siempre.
public sealed class FeeCharge
{
    public int Id { get; set; }

    public int MemberId { get; set; }

    public int FeeTypeId { get; set; }

    public string Concept { get; set; } = "";

    public DateOnly? PeriodStart { get; set; }

    public DateOnly? PeriodEnd { get; set; }

    public decimal Amount { get; set; }

    public DateOnly DueDate { get; set; }

    public DateTime? CancelledAtUtc { get; set; }

    public string? CancelReason { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    // Cuota mensual generada sola (RecurringFeeService), frente a una cuota
    // periódica generada a mano o a una extraordinaria. Es lo que permite
    // exigir una sola cuota mensual por socio y mes sea cual sea el tipo.
    public bool IsRecurring { get; set; }

    public Members.Member? Member { get; set; }

    public FeeType? FeeType { get; set; }

    public ICollection<FeePayment> Payments { get; set; } = [];

    // Lo pagado hasta ahora (con los pagos cargados).
    public decimal PaidAmount() => Payments.Sum(p => p.Amount);

    // Anula la deuda con un motivo ya limpio (FeeRules.CleanCancelReason o
    // un FeeCancelReasons). Una anulada no se vuelve a anular, y con pagos
    // tampoco (FeeRules.EnsureCanCancel).
    public void Cancel(string reason, DateTime cancelledAtUtc)
    {
        FeeRules.EnsureCanCancel(Id, CancelledAtUtc is not null, Payments.Count > 0);
        CancelledAtUtc = cancelledAtUtc;
        CancelReason = reason;
    }

    // Rehabilita un mes que anuló una baja. Una anulación a mano no se toca.
    public bool ReactivateAfterLeave()
    {
        if (!FeeRules.IsCancelledByLeave(this))
        {
            return false;
        }

        CancelledAtUtc = null;
        CancelReason = null;
        return true;
    }

    // Registra un pago. Comprueba el importe, que la deuda no esté anulada y
    // que no supere lo pendiente salvo con allowOverpayment. El pago queda
    // en Payments y se guarda con IUnitOfWork.
    public FeePayment RecordPayment(
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method,
        int? bankTransactionId,
        int? recordedByMemberId,
        string? notes,
        bool allowOverpayment,
        DateTime recordedAtUtc)
    {
        FeeRules.EnsureAmount(amount);
        var cleanNotes = FeeRules.CleanNotes(notes);
        if (CancelledAtUtc is not null)
        {
            throw new InvalidOperationException($"La deuda {Id} está anulada y no admite pagos.");
        }

        FeeRules.EnsureCanPay(amount, Amount - PaidAmount(), allowOverpayment);

        var payment = new FeePayment
        {
            FeeChargeId = Id,
            Amount = amount,
            PaidOn = paidOn,
            Method = method,
            BankTransactionId = bankTransactionId,
            RecordedByMemberId = recordedByMemberId,
            RecordedAtUtc = recordedAtUtc,
            Notes = cleanNotes,
        };
        Payments.Add(payment);
        return payment;
    }

    // Quita un pago suelto. Los del banco y los enlazados a un apunte de
    // caja no se quitan por aquí (FeeRules.EnsureCanRemovePayment). Devuelve
    // el pago para que el repositorio lo borre.
    public FeePayment RemovePayment(int paymentId, bool linkedToCashEntry)
    {
        var payment = Payments.FirstOrDefault(p => p.Id == paymentId)
            ?? throw new KeyNotFoundException($"No existe el pago {paymentId}.");
        FeeRules.EnsureCanRemovePayment(payment, linkedToCashEntry);
        Payments.Remove(payment);
        return payment;
    }

    // Quita el pago de un apunte de caja, al borrar ese apunte desde la caja
    // (Ledger). Es el único camino para esos pagos: RemovePayment los
    // rechaza a propósito. Devuelve el pago para que el repositorio lo
    // borre, o null si la deuda ya no lo tiene.
    public FeePayment? RemoveCashPayment(int paymentId)
    {
        var payment = Payments.FirstOrDefault(p => p.Id == paymentId);
        if (payment is not null)
        {
            Payments.Remove(payment);
        }

        return payment;
    }

    // Quita un pago que llegó por el banco, al deshacer la conciliación de
    // su movimiento (Banking). Es el único camino para esos pagos:
    // RemovePayment los rechaza a propósito. Un pago que no es del banco no
    // se quita por aquí. Devuelve el pago para que el repositorio lo borre,
    // o null si la deuda ya no lo tiene.
    public FeePayment? RemoveBankPayment(int paymentId)
    {
        var payment = Payments.FirstOrDefault(p => p.Id == paymentId);
        if (payment is null)
        {
            return null;
        }

        if (payment.BankTransactionId is null)
        {
            throw new InvalidOperationException($"El pago {paymentId} no llegó por el banco.");
        }

        Payments.Remove(payment);
        return payment;
    }
}
