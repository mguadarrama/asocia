namespace Asocia.Core.Fees;

public sealed class FeeType
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public FeeKind Kind { get; set; }

    public FeePeriod Period { get; set; }

    public decimal DefaultAmount { get; set; }

    public bool IsActive { get; set; }

    // Día de vencimiento dentro del mes (1-28). Solo vale con Period == Monthly.
    public int DueDay { get; set; } = 10;

    // Días antes de fin de mes desde los que un pago cuenta para el mes
    // siguiente (0-15). Solo vale con Period == Monthly.
    public int EarlyPaymentDays { get; set; } = 5;

    public string? Description { get; set; }

    public ICollection<FeeCharge> Charges { get; set; } = [];

    // Copia los valores ya normalizados y validados por
    // FeeRules.NormalizeFeeType.
    public void Apply(NormalizedFeeType values)
    {
        ArgumentNullException.ThrowIfNull(values);
        Name = values.Name;
        Kind = values.Kind;
        Period = values.Period;
        DefaultAmount = values.DefaultAmount;
        Description = values.Description;
        DueDay = values.DueDay;
        EarlyPaymentDays = values.EarlyPaymentDays;
    }
}
