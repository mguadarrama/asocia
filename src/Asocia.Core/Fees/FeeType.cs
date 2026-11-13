namespace Asocia.Core.Fees;

public sealed class FeeType
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public FeeKind Kind { get; set; }

    public FeePeriod Period { get; set; }

    public decimal DefaultAmount { get; set; }

    public bool IsActive { get; set; }

    public string? Description { get; set; }

    public ICollection<FeeCharge> Charges { get; set; } = [];
}
