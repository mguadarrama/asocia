using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Tests.Fees.UseCases;
using Asocia.Tests.Settings.UseCases;

namespace Asocia.Tests.Banking.UseCases;

// Adaptadores falsos en memoria para probar los casos de uso de Banking sin
// SQLite. Como en Fees y Ledger, las filas nuevas reciben su id al guardar
// (FakeUnitOfWork.Saving) y los índices únicos se comprueban en ese momento
// con UniqueConstraintException, como EfUnitOfWork.
internal sealed class FakeBankAccountRepository : IBankAccountRepository
{
    private int _nextId = 20;

    public FakeBankAccountRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<BankAccount> Accounts { get; } = [];

    public BankAccount AddAccount(int id, string iban = "ES0000000000000000000001", string name = "Compte inventat")
    {
        var account = new BankAccount { Id = id, Iban = iban, DisplayName = name, ParserKey = "fake" };
        Accounts.Add(account);
        return account;
    }

    public Task<BankAccount?> FindAsync(int accountId, CancellationToken ct = default) =>
        Task.FromResult(Accounts.FirstOrDefault(a => a.Id == accountId && a.Id != 0));

    public Task<BankAccount?> FindByIbanAsync(string normalizedIban, CancellationToken ct = default) =>
        Task.FromResult(Accounts.FirstOrDefault(a => a.Iban == normalizedIban));

    public void Add(BankAccount account) => Accounts.Add(account);

    private void OnSaving()
    {
        if (Accounts.GroupBy(a => a.Iban).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var account in Accounts.Where(a => a.Id == 0))
        {
            account.Id = _nextId++;
        }
    }
}

internal sealed class FakeBankImportRepository : IBankImportRepository
{
    private readonly FakeBankAccountRepository _accounts;
    private int _nextId = 40;

    public FakeBankImportRepository(FakeUnitOfWork unitOfWork, FakeBankAccountRepository accounts)
    {
        _accounts = accounts;
        unitOfWork.Saving += OnSaving;
    }

    public List<BankStatementImport> Imports { get; } = [];

    // Como AsNoTracking con Include: copias con su cuenta.
    public Task<IReadOnlyList<BankStatementImport>> ListByFileSha256Async(
        string fileSha256, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<BankStatementImport>>(Imports
            .Where(i => i.FileSha256 == fileSha256 && i.Id != 0)
            .OrderBy(i => i.Id)
            .Select(i => new BankStatementImport
            {
                Id = i.Id,
                BankAccountId = i.BankAccountId,
                OriginalFileName = i.OriginalFileName,
                FileSha256 = i.FileSha256,
                ImportedAtUtc = i.ImportedAtUtc,
                ImportedByMemberId = i.ImportedByMemberId,
                TotalRows = i.TotalRows,
                NewRows = i.NewRows,
                DuplicateRows = i.DuplicateRows,
                SkippedBeforeDate = i.SkippedBeforeDate,
                SkippedAfterDate = i.SkippedAfterDate,
                FirstBookingDate = i.FirstBookingDate,
                LastBookingDate = i.LastBookingDate,
                BankAccount = _accounts.Accounts.FirstOrDefault(a => a.Id == i.BankAccountId),
            })
            .ToList());

    public void Add(BankStatementImport import) => Imports.Add(import);

    private void OnSaving()
    {
        foreach (var import in Imports.Where(i => i.Id == 0))
        {
            import.Id = _nextId++;
        }
    }
}

internal sealed class FakeBankMovementRepository : IBankMovementRepository
{
    private readonly FakeFeeChargeRepository _charges;
    private int _nextId = 3000;

    public FakeBankMovementRepository(FakeUnitOfWork unitOfWork, FakeFeeChargeRepository charges)
    {
        _charges = charges;
        unitOfWork.Saving += OnSaving;
    }

    public List<BankTransaction> Transactions { get; } = [];

    public int FindCalls { get; private set; }

    public BankTransaction AddTransaction(
        int id,
        decimal amount,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "TRANSF AL SEU FAVOR",
        string details = "",
        DateOnly? date = null,
        int bankAccountId = 1)
    {
        var transaction = new BankTransaction
        {
            Id = id,
            BankAccountId = bankAccountId,
            BookingDate = date ?? new DateOnly(2027, 3, 1),
            ValueDate = date ?? new DateOnly(2027, 3, 1),
            Movement = movement,
            Details = details,
            Amount = amount,
            Status = status,
            Fingerprint = $"huella-{id}",
        };
        Transactions.Add(transaction);
        return transaction;
    }

    public Task<BankTransaction?> FindAsync(int transactionId, CancellationToken ct = default)
    {
        FindCalls++;
        return Task.FromResult(Transactions.FirstOrDefault(t => t.Id == transactionId && t.Id != 0));
    }

    public Task<IReadOnlyList<BankTransaction>> ListUnreviewedIncomesAsync(
        int bankAccountId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<BankTransaction>>(Transactions
            .Where(t => t.BankAccountId == bankAccountId
                && t.Status == BankTransactionStatus.Unreviewed
                && t.Amount > 0)
            .OrderBy(t => t.BookingDate)
            .ThenBy(t => t.Id)
            .ToList());

    public Task<IReadOnlySet<string>> ListKnownFingerprintsAsync(
        int bankAccountId, IReadOnlyCollection<string> fingerprints, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<string>>(Transactions
            .Where(t => t.BankAccountId == bankAccountId && t.Id != 0 && fingerprints.Contains(t.Fingerprint))
            .Select(t => t.Fingerprint)
            .ToHashSet(StringComparer.Ordinal));

    // Los pagos guardados de las deudas del socio (los quitados ya no
    // están en la colección de su deuda).
    public Task<IReadOnlyList<BankMovementText>> ListMatchedTextsForMemberAsync(
        int memberId, int exceptTransactionId, CancellationToken ct = default)
    {
        var paid = _charges.Charges
            .Where(c => c.MemberId == memberId)
            .SelectMany(c => c.Payments)
            .Where(p => p.BankTransactionId is not null)
            .Select(p => p.BankTransactionId!.Value)
            .ToHashSet();
        return Task.FromResult<IReadOnlyList<BankMovementText>>(Transactions
            .Where(t => t.Id != exceptTransactionId
                && t.Status == BankTransactionStatus.Matched
                && paid.Contains(t.Id))
            .Select(t => new BankMovementText(t.Movement, t.Details))
            .ToList());
    }

    public void AddRange(IEnumerable<BankTransaction> transactions) => Transactions.AddRange(transactions);

    private void OnSaving()
    {
        // Índice único (BankAccountId, Fingerprint) de BankTransactionConfiguration.
        if (Transactions.GroupBy(t => (t.BankAccountId, t.Fingerprint)).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var transaction in Transactions.Where(t => t.Id == 0))
        {
            transaction.Id = _nextId++;
        }
    }
}

internal sealed class FakeBankStatementImportQueries : IBankStatementImportQueryService
{
    public int Calls { get; private set; }

    public Task<IReadOnlyList<BankStatementImportRow>> ListImportsAsync(CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<BankStatementImportRow>>([]);
    }
}

internal sealed class FakeBankAccountQueries : IBankAccountQueryService
{
    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<BankAccountSummary>> ListAsync(CancellationToken ct = default)
    {
        Calls.Add("list");
        return Task.FromResult<IReadOnlyList<BankAccountSummary>>([]);
    }

    public Task<BankAccountDetails?> GetAsync(int accountId, CancellationToken ct = default)
    {
        Calls.Add($"get:{accountId}");
        return Task.FromResult<BankAccountDetails?>(null);
    }
}

internal sealed class FakePayerAliasRepository : IPayerAliasRepository
{
    private int _nextId = 70;

    public FakePayerAliasRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<MemberPayerAlias> Aliases { get; } = [];

    public List<MemberPayerAlias> Removed { get; } = [];

    public Task<bool> ExistsAsync(int memberId, string text, CancellationToken ct = default) =>
        Task.FromResult(Aliases.Any(a => a.MemberId == memberId && a.Text == text && a.Id != 0));

    public Task<MemberPayerAlias?> FindAsync(int memberId, string text, CancellationToken ct = default) =>
        Task.FromResult(Aliases.FirstOrDefault(a => a.MemberId == memberId && a.Text == text));

    public void Add(MemberPayerAlias alias) => Aliases.Add(alias);

    public void Remove(MemberPayerAlias alias)
    {
        Aliases.Remove(alias);
        Removed.Add(alias);
    }

    private void OnSaving()
    {
        // Índice único (MemberId, Text) de MemberPayerAliasConfiguration.
        if (Aliases.GroupBy(a => (a.MemberId, a.Text)).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var alias in Aliases.Where(a => a.Id == 0))
        {
            alias.Id = _nextId++;
        }
    }
}

// Candidatos calculados con los fakes de socios, deudas y alias, como
// ReconciliationCandidates: socios reales activos por número, con sus
// deudas no anuladas con pendiente.
internal sealed class FakePaymentCandidateQueries(
    Asocia.Tests.Members.UseCases.FakeMemberRepository members,
    FakeFeeChargeRepository charges,
    FakePayerAliasRepository aliases) : IPaymentCandidateQueryService
{
    public List<DateOnly> Calls { get; } = [];

    public Task<IReadOnlyList<PaymentCandidate>> LoadAsync(DateOnly today, CancellationToken ct = default)
    {
        Calls.Add(today);
        return Task.FromResult<IReadOnlyList<PaymentCandidate>>(members.Members
            .Where(m => !m.IsSystemAccount && m.LeftOn == null)
            .OrderBy(m => m.MemberNumber)
            .Select(m => new PaymentCandidate(
                m.Id,
                m.MemberNumber ?? 0,
                m.FirstName,
                m.LastName,
                aliases.Aliases.Where(a => a.MemberId == m.Id).Select(a => a.Text).ToList(),
                charges.Charges
                    .Where(c => c.MemberId == m.Id && c.CancelledAtUtc == null)
                    .OrderBy(c => c.DueDate)
                    .ThenBy(c => c.Id)
                    .Select(c => (Charge: c, State: FeeChargeStatusCalculator.Compute(c, c.Payments, today)))
                    .Where(x => x.State.PendingAmount > 0)
                    .Select(x => new CandidateCharge(x.Charge.Id, x.Charge.Concept, x.State.PendingAmount, x.Charge.DueDate))
                    .ToList()))
            .ToList());
    }
}

internal sealed class FakeReconciliationReviewQueries : IReconciliationReviewQueryService
{
    public List<string> Calls { get; } = [];

    public Task<ReconcileList?> LoadAsync(int? accountId, int page, CancellationToken ct = default)
    {
        Calls.Add($"load:{accountId}:{page}");
        return Task.FromResult<ReconcileList?>(null);
    }

    public Task<MemberSearchResult?> SearchMembersAsync(
        int? accountId, int page, int transactionId, string? query, CancellationToken ct = default)
    {
        Calls.Add($"search:{accountId}:{page}:{transactionId}:{query}");
        return Task.FromResult<MemberSearchResult?>(null);
    }

    public Task<ReconcileDone?> GetDoneAsync(int transactionId, CancellationToken ct = default)
    {
        Calls.Add($"done:{transactionId}");
        return Task.FromResult<ReconcileDone?>(null);
    }
}

// Parser de prueba: reconoce los ficheros cuyo contenido empieza por su
// marca (como los reales, que miran el contenido y no la extensión) y
// devuelve los movimientos que se le den.
internal sealed class FakeStatementParser(string key, string marker, ParsedStatement statement) : IBankStatementParser
{
    public string Key => key;

    public string DisplayName => key;

    public Exception? FailWith { get; set; }

    public bool CanParse(string fileName, Stream content)
    {
        using var reader = new StreamReader(content, leaveOpen: true);
        var text = reader.ReadToEnd();
        content.Position = 0;
        return text.StartsWith(marker, StringComparison.Ordinal);
    }

    public ParsedStatement Parse(Stream content) =>
        FailWith is { } failure ? throw failure : statement;
}

// Todos los fakes de un scope, montados como el contenedor: comparten el
// FakeUnitOfWork de Fees, igual que los adaptadores EF comparten el contexto.
internal sealed class BankingWorld
{
    public BankingWorld()
    {
        Accounts = new FakeBankAccountRepository(UnitOfWork);
        Imports = new FakeBankImportRepository(UnitOfWork, Accounts);
        Movements = new FakeBankMovementRepository(UnitOfWork, Fees.Charges);
        Aliases = new FakePayerAliasRepository(UnitOfWork);
        Candidates = new FakePaymentCandidateQueries(Fees.Members, Fees.Charges, Aliases);
    }

    public FeesWorld Fees { get; } = new();

    public FakeUnitOfWork UnitOfWork => Fees.UnitOfWork;

    public Asocia.Tests.Support.FakeTimeProvider Time => Fees.Time;

    public FakeBankAccountRepository Accounts { get; }

    public FakeBankImportRepository Imports { get; }

    public FakeBankMovementRepository Movements { get; }

    public FakeBankStatementImportQueries ImportQueries { get; } = new();

    public FakeBankAccountQueries AccountQueries { get; } = new();

    public FakePayerAliasRepository Aliases { get; }

    public FakePaymentCandidateQueries Candidates { get; }

    public MatchingWeights Weights { get; } = new();

    public Asocia.Tests.Members.UseCases.FakeAssociationClock Clock => Fees.Clock;

    // Planificador de meses real por defecto (sobre los fakes de Fees).
    public IRecurringFeeService? Recurring { get; set; }

    public PaymentReconciliationService Reconciliation() =>
        new(
            Movements,
            Fees.Members,
            Fees.Charges,
            Aliases,
            Candidates,
            Fees.FeeChargeService(),
            new PaymentMatcher(Weights),
            Weights,
            Recurring ?? Fees.RecurringFeeService(),
            Fees.ReceiptService(),
            UnitOfWork,
            Clock,
            Time);

    public BankAccountService BankAccountService() => new(Accounts, AccountQueries, UnitOfWork);

    public FakeReconciliationReviewQueries ReviewQueries { get; } = new();

    public ReconciliationReviewService ReconciliationReview(IPaymentReconciliationService? reconciliation = null) =>
        new(
            ReviewQueries,
            reconciliation ?? Reconciliation(),
            Recurring ?? Fees.RecurringFeeService(),
            Movements,
            Fees.Members,
            Fees.FeeTypes,
            UnitOfWork);

    public BankStatementImporter Importer(params IBankStatementParser[] parsers) =>
        new(parsers, Imports, Accounts, Movements, ImportQueries, UnitOfWork, Time);
}
