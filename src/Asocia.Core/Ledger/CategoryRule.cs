namespace Asocia.Core.Ledger;

// Regla aprendida: relaciona el texto normalizado de un movimiento con una
// categoria. Si DetailsKey es null la regla solo mira Moviment; si tiene
// valor, exige que coincidan Moviment y Mes dades.
public sealed class CategoryRule
{
    public int Id { get; set; }

    public int CategoryId { get; set; }

    public string MovementKey { get; set; } = "";

    public string? DetailsKey { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public int? CreatedByMemberId { get; set; }

    public LedgerCategory? Category { get; set; }
}
