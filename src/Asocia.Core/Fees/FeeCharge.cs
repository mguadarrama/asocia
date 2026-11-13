namespace Asocia.Core.Fees;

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

    public Members.Member? Member { get; set; }

    public FeeType? FeeType { get; set; }

    public ICollection<FeePayment> Payments { get; set; } = [];
}
