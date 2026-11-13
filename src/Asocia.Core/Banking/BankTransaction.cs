namespace Asocia.Core.Banking;

public sealed class BankTransaction
{
    public int Id { get; set; }

    public int BankAccountId { get; set; }

    public int ImportId { get; set; }

    public DateOnly BookingDate { get; set; }

    public DateOnly ValueDate { get; set; }

    public string Movement { get; set; } = "";

    public string Details { get; set; } = "";

    // Positivo si es ingreso, negativo si es gasto.
    public decimal Amount { get; set; }

    public decimal? Balance { get; set; }

    // Unico por cuenta. Lo calcula la tarea 031.
    public string Fingerprint { get; set; } = "";

    public BankTransactionStatus Status { get; set; }

    // Categoria del libro de caja (modulo Ledger). Null mientras no se ha
    // clasificado.
    public int? CategoryId { get; set; }

    public int? ReviewedByMemberId { get; set; }

    public DateTime? ReviewedAtUtc { get; set; }

    public BankAccount? BankAccount { get; set; }

    public BankStatementImport? Import { get; set; }
}
