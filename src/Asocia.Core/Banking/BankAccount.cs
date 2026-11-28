namespace Asocia.Core.Banking;

public sealed class BankAccount
{
    public int Id { get; set; }

    public string DisplayName { get; set; } = "";

    // Sin espacios y en mayusculas.
    public string Iban { get; set; } = "";

    // Por ejemplo "caixabank".
    public string ParserKey { get; set; } = "";

    public DateTime CreatedAtUtc { get; set; }

    public ICollection<BankStatementImport> Imports { get; set; } = [];

    public ICollection<BankTransaction> Transactions { get; set; } = [];
}
