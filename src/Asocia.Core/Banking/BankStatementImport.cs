namespace Asocia.Core.Banking;

public sealed class BankStatementImport
{
    public int Id { get; set; }

    public int BankAccountId { get; set; }

    public string OriginalFileName { get; set; } = "";

    public string FileSha256 { get; set; } = "";

    public DateTime ImportedAtUtc { get; set; }

    public int? ImportedByMemberId { get; set; }

    public int TotalRows { get; set; }

    public int NewRows { get; set; }

    public int DuplicateRows { get; set; }

    public DateOnly? FirstBookingDate { get; set; }

    public DateOnly? LastBookingDate { get; set; }

    public BankAccount? BankAccount { get; set; }

    public ICollection<BankTransaction> Transactions { get; set; } = [];
}
