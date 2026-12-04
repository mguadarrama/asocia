namespace Asocia.Core.Members;

// Una aportacion al capital social de un socio (modulo de cooperativas).
// El importe es positivo cuando el socio aporta y negativo cuando se le
// devuelve parte del capital (por ejemplo, al darse de baja). El saldo del
// socio es la suma de sus movimientos y nunca puede quedar negativo.
public sealed class CapitalContribution
{
    public int Id { get; set; }

    public int MemberId { get; set; }

    // Fecha con la que la cooperativa apunta la aportacion o la devolucion.
    public DateOnly EntryDate { get; set; }

    public decimal Amount { get; set; }

    // Concepto libre y opcional (por ejemplo, "Aportacion obligatoria").
    public string? Concept { get; set; }

    // Quien lo apunto, para el rastro de la ficha (RGPD).
    public int? RecordedByMemberId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public Member? Member { get; set; }
}
