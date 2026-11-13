namespace Asocia.Core.Ledger;

// Caja de efectivo de la asociacion. Normalmente hay una sola, pero el
// modelo admite varias (por ejemplo, una por sede). No se crea ninguna por
// defecto: la crea el tesorero con su saldo inicial.
public sealed class CashAccount
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    // Saldo con el que empieza la caja el dia OpeningDate.
    public decimal OpeningBalance { get; set; }

    public DateOnly OpeningDate { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<CashEntry> Entries { get; set; } = [];
}
