namespace Asocia.Core.Fees;

public sealed class FeePayment
{
    public int Id { get; set; }

    public int FeeChargeId { get; set; }

    public decimal Amount { get; set; }

    public DateOnly PaidOn { get; set; }

    public PaymentMethod Method { get; set; }

    public int? BankTransactionId { get; set; }

    public int? RecordedByMemberId { get; set; }

    public DateTime RecordedAtUtc { get; set; }

    public string? Notes { get; set; }

    public FeeCharge? FeeCharge { get; set; }
}
