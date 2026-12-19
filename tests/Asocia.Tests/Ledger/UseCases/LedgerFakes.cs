using Asocia.Core.Banking;
using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Tests.Fees.UseCases;
using Asocia.Tests.Settings.UseCases;

namespace Asocia.Tests.Ledger.UseCases;

// Adaptadores falsos en memoria para probar los casos de uso de Ledger sin
// SQLite. Como en Fees, las filas nuevas reciben su id al guardar
// (FakeUnitOfWork.Saving) y los índices únicos se comprueban en ese momento
// con UniqueConstraintException, como EfUnitOfWork.
internal sealed class FakeLedgerCategoryRepository : ILedgerCategoryRepository
{
    private int _nextId = 300;

    public FakeLedgerCategoryRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<LedgerCategory> Categories { get; } = [];

    // Simula otra petición que guarda el mismo nombre a la vez: la
    // comprobación previa no lo ve y el índice único salta al guardar.
    public bool HideDuplicatesFromCheck { get; set; }

    public LedgerCategory AddCategory(
        int id, LedgerCategoryKind kind = LedgerCategoryKind.Expense, bool active = true, string? name = null)
    {
        var category = new LedgerCategory
        {
            Id = id,
            Name = name ?? $"Categoria inventada {id}",
            Kind = kind,
            IsActive = active,
            SortOrder = id * 10,
        };
        Categories.Add(category);
        return category;
    }

    public Task<LedgerCategory?> FindAsync(int categoryId, CancellationToken ct = default) =>
        Task.FromResult(Categories.FirstOrDefault(c => c.Id == categoryId && c.Id != 0));

    public Task<bool> NameExistsAsync(string name, int? exceptCategoryId = null, CancellationToken ct = default) =>
        Task.FromResult(!HideDuplicatesFromCheck
            && Categories.Any(c => c.Id != exceptCategoryId && c.Name == name));

    public void Add(LedgerCategory category) => Categories.Add(category);

    private void OnSaving()
    {
        if (Categories.GroupBy(c => c.Name).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var category in Categories.Where(c => c.Id == 0))
        {
            category.Id = _nextId++;
        }
    }
}

internal sealed class FakeLedgerCategoryQueries : ILedgerCategoryQueryService
{
    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<LedgerCategoryItem>> ListAsync(CancellationToken ct = default)
    {
        Calls.Add("list");
        return Task.FromResult<IReadOnlyList<LedgerCategoryItem>>([]);
    }

    public Task<LedgerCategoryItem?> GetAsync(int id, CancellationToken ct = default)
    {
        Calls.Add($"get:{id}");
        return Task.FromResult<LedgerCategoryItem?>(null);
    }

    public Task<int> GetNextSortOrderAsync(LedgerCategoryKind kind, CancellationToken ct = default)
    {
        Calls.Add($"next:{kind}");
        return Task.FromResult(10);
    }
}

internal sealed class FakeCashAccountRepository : ICashAccountRepository
{
    private int _nextId = 50;

    public FakeCashAccountRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<CashAccount> Accounts { get; } = [];

    public bool HideDuplicatesFromCheck { get; set; }

    public CashAccount AddAccount(int id, bool active = true, decimal opening = 0m, string? name = null)
    {
        var account = new CashAccount
        {
            Id = id,
            Name = name ?? $"Caixa inventada {id}",
            OpeningBalance = opening,
            OpeningDate = new DateOnly(2027, 1, 1),
            IsActive = active,
        };
        Accounts.Add(account);
        return account;
    }

    public Task<CashAccount?> FindAsync(int cashAccountId, CancellationToken ct = default) =>
        Task.FromResult(Accounts.FirstOrDefault(a => a.Id == cashAccountId && a.Id != 0));

    public Task<bool> NameExistsAsync(string name, int? exceptCashAccountId = null, CancellationToken ct = default) =>
        Task.FromResult(!HideDuplicatesFromCheck
            && Accounts.Any(a => a.Id != exceptCashAccountId && a.Name == name));

    public void Add(CashAccount account) => Accounts.Add(account);

    private void OnSaving()
    {
        if (Accounts.GroupBy(a => a.Name).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var account in Accounts.Where(a => a.Id == 0))
        {
            account.Id = _nextId++;
        }
    }
}

internal sealed class FakeCashAccountQueries : ICashAccountQueryService
{
    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<CashAccountRow>> ListAsync(CancellationToken ct = default)
    {
        Calls.Add("list");
        return Task.FromResult<IReadOnlyList<CashAccountRow>>([]);
    }

    public Task<CashAccountItem?> GetAsync(int id, CancellationToken ct = default)
    {
        Calls.Add($"get:{id}");
        return Task.FromResult<CashAccountItem?>(null);
    }
}

internal sealed class FakeCashMovementRepository : ICashMovementRepository
{
    private int _nextId = 800;

    public FakeCashMovementRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<CashEntry> Entries { get; } = [];

    public List<CashEntry> Removed { get; } = [];

    public CashEntry AddEntry(int id, int cashAccountId, decimal amount, int? feePaymentId = null, DateOnly? date = null)
    {
        var entry = new CashEntry
        {
            Id = id,
            CashAccountId = cashAccountId,
            Date = date ?? new DateOnly(2027, 3, 1),
            Description = $"Apunt inventat {id}",
            Amount = amount,
            FeePaymentId = feePaymentId,
        };
        Entries.Add(entry);
        return entry;
    }

    public Task<CashEntry?> FindAsync(int entryId, CancellationToken ct = default) =>
        Task.FromResult(Entries.FirstOrDefault(e => e.Id == entryId && e.Id != 0));

    public Task<bool> ExistsAsync(int entryId, CancellationToken ct = default) =>
        Task.FromResult(Entries.Any(e => e.Id == entryId && e.Id != 0));

    public void Add(CashEntry entry) => Entries.Add(entry);

    public void AddRange(IEnumerable<CashEntry> entries) => Entries.AddRange(entries);

    public void Remove(CashEntry entry)
    {
        Entries.Remove(entry);
        Removed.Add(entry);
    }

    private void OnSaving()
    {
        // Índice único filtrado de CashEntryConfiguration: un pago de cuota
        // solo puede estar en un apunte.
        if (Entries.Where(e => e.FeePaymentId != null).GroupBy(e => e.FeePaymentId).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var entry in Entries.Where(e => e.Id == 0))
        {
            entry.Id = _nextId++;
        }
    }
}

internal sealed class FakeCashBookQueries : ICashBookQueryService
{
    public List<string> Calls { get; } = [];

    public Task<CashBookPage> GetPageAsync(CashBookQuery query, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<CashEntryEdit?> GetEntryAsync(int entryId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<CashFeeMember>> SearchFeeMembersAsync(
        string? query, DateOnly today, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<decimal> GetBalanceAsync(int cashAccountId, DateOnly date, CancellationToken ct = default)
    {
        Calls.Add($"balance:{cashAccountId}:{date:yyyy-MM-dd}");
        return Task.FromResult(1m);
    }

    public Task<decimal> GetTotalBalanceAsync(DateOnly date, CancellationToken ct = default)
    {
        Calls.Add($"total:{date:yyyy-MM-dd}");
        return Task.FromResult(2m);
    }

    public Task<IReadOnlyList<CashEntry>> GetEntriesAsync(int cashAccountId, CancellationToken ct = default)
    {
        Calls.Add($"entries:{cashAccountId}");
        return Task.FromResult<IReadOnlyList<CashEntry>>([]);
    }
}

// Planificador de meses falso: devuelve el orden de deudas que se le diga,
// como IRecurringFeeService.OrderChargesForAmountAsync.
internal sealed class FakeChargeOrder : IRecurringFeeService
{
    public List<int> Order { get; } = [];

    public Task<int> EnsureChargesAsync(DateOnly today, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<FeeCharge> EnsureMonthChargeAsync(int memberId, DateOnly periodStart, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<SuggestedMonth> SuggestMonthAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<MonthOption>> GetMonthOptionsAsync(
        int memberId, DateOnly bookingDate, decimal? amount = null, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<int>> OrderChargesForAmountAsync(
        int memberId, DateOnly chosenMonth, decimal amount, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<int>>(Order.ToList());
}

internal sealed class FakeLedgerBankTransactionRepository : ILedgerBankTransactionRepository
{
    public List<BankTransaction> Transactions { get; } = [];

    public BankTransaction AddTransaction(
        int id,
        decimal amount,
        BankTransactionStatus status = BankTransactionStatus.Unreviewed,
        string movement = "REBUT",
        string details = "",
        DateOnly? date = null)
    {
        var transaction = new BankTransaction
        {
            Id = id,
            BookingDate = date ?? new DateOnly(2027, 3, 1),
            ValueDate = date ?? new DateOnly(2027, 3, 1),
            Movement = movement,
            Details = details,
            Amount = amount,
            Status = status,
        };
        Transactions.Add(transaction);
        return transaction;
    }

    public Task<BankTransaction?> FindAsync(int transactionId, CancellationToken ct = default) =>
        Task.FromResult(Transactions.FirstOrDefault(t => t.Id == transactionId));

    public Task<bool> ExistsAsync(int transactionId, CancellationToken ct = default) =>
        Task.FromResult(Transactions.Any(t => t.Id == transactionId));

    public Task<IReadOnlyList<BankTransaction>> ListPendingCategorizationAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<BankTransaction>>(Transactions
            .Where(t => (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
                || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee))
            .ToList());
}

internal sealed class FakeCategoryRuleRepository : ICategoryRuleRepository
{
    private readonly FakeLedgerCategoryRepository _categories;
    private int _nextId = 400;

    public FakeCategoryRuleRepository(FakeUnitOfWork unitOfWork, FakeLedgerCategoryRepository categories)
    {
        _categories = categories;
        unitOfWork.Saving += OnSaving;
    }

    public List<CategoryRule> Rules { get; } = [];

    public List<CategoryRule> Removed { get; } = [];

    public CategoryRule AddRule(int id, LedgerCategory category, string movementKey, string? detailsKey = null)
    {
        var rule = new CategoryRule
        {
            Id = id,
            CategoryId = category.Id,
            Category = category,
            MovementKey = movementKey,
            DetailsKey = detailsKey,
        };
        Rules.Add(rule);
        return rule;
    }

    public Task<CategoryRule?> FindAsync(int ruleId, CancellationToken ct = default) =>
        Task.FromResult(Rules.FirstOrDefault(r => r.Id == ruleId && r.Id != 0));

    public Task<CategoryRule?> FindWithCategoryAsync(int ruleId, CancellationToken ct = default) =>
        FindAsync(ruleId, ct);

    public Task<CategoryRule?> FindByKeysAsync(string movementKey, string? detailsKey, CancellationToken ct = default) =>
        Task.FromResult(Rules.FirstOrDefault(r => r.MovementKey == movementKey && r.DetailsKey == detailsKey));

    // Como AsNoTracking: copias con su categoría, para que el caso de uso no
    // pueda cambiar las reglas guardadas por error.
    public Task<IReadOnlyList<CategoryRule>> ListWithCategoryUntrackedAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CategoryRule>>(Rules
            .Select(r => new CategoryRule
            {
                Id = r.Id,
                CategoryId = r.CategoryId,
                Category = _categories.Categories.FirstOrDefault(c => c.Id == r.CategoryId),
                MovementKey = r.MovementKey,
                DetailsKey = r.DetailsKey,
            })
            .ToList());

    public void Add(CategoryRule rule) => Rules.Add(rule);

    public void Remove(CategoryRule rule)
    {
        Rules.Remove(rule);
        Removed.Add(rule);
    }

    private void OnSaving()
    {
        if (Rules.GroupBy(r => (r.MovementKey, r.DetailsKey)).Any(g => g.Count() > 1))
        {
            throw new UniqueConstraintException();
        }

        foreach (var rule in Rules.Where(r => r.Id == 0))
        {
            rule.Id = _nextId++;
        }
    }
}

internal sealed class FakeCategoryRuleQueries : ICategoryRuleQueryService
{
    public int Calls { get; private set; }

    public Task<IReadOnlyList<CategoryRuleRow>> GetRulesAsync(CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<CategoryRuleRow>>([]);
    }
}

internal sealed class FakeSupportingDocumentRepository : ISupportingDocumentRepository
{
    private int _nextId = 600;

    public FakeSupportingDocumentRepository(FakeUnitOfWork unitOfWork)
    {
        unitOfWork.Saving += OnSaving;
    }

    public List<SupportingDocument> Documents { get; } = [];

    public SupportingDocument AddDocument(int id, string storedFileName = "guardat.pdf")
    {
        var document = new SupportingDocument
        {
            Id = id,
            OriginalFileName = "factura.pdf",
            ContentType = SupportingDocumentFile.Pdf,
            SizeBytes = 10,
            StoredFileName = storedFileName,
        };
        Documents.Add(document);
        return document;
    }

    public Task<SupportingDocument?> FindAsync(int documentId, CancellationToken ct = default) =>
        Task.FromResult(Documents.FirstOrDefault(d => d.Id == documentId && d.Id != 0));

    public void Add(SupportingDocument document) => Documents.Add(document);

    public void Remove(SupportingDocument document) => Documents.Remove(document);

    private void OnSaving()
    {
        foreach (var document in Documents.Where(d => d.Id == 0))
        {
            document.Id = _nextId++;
        }
    }
}

internal sealed class FakeDocumentStorage : IDocumentStorage
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public List<string> Deleted { get; } = [];

    public Task SaveAsync(string storedFileName, byte[] content, CancellationToken ct = default)
    {
        if (!Files.TryAdd(storedFileName, content))
        {
            throw new IOException("El fichero ya existe.");
        }

        return Task.CompletedTask;
    }

    public Stream? OpenRead(string storedFileName) =>
        Files.TryGetValue(storedFileName, out var content) ? new MemoryStream(content, writable: false) : null;

    public void DeleteQuietly(string storedFileName)
    {
        Deleted.Add(storedFileName);
        Files.Remove(storedFileName);
    }
}

// Lecturas falsas: la ficha sale del repositorio falso, sin nombres de
// socios ni etiquetas de movimiento (eso lo prueba el adaptador real).
internal sealed class FakeSupportingDocumentQueries(FakeSupportingDocumentRepository documents)
    : ISupportingDocumentQueryService
{
    public List<string> Calls { get; } = [];

    public Task<SupportingDocumentItem?> GetAsync(int id, CancellationToken ct = default)
    {
        Calls.Add($"get:{id}");
        var document = documents.Documents.FirstOrDefault(d => d.Id == id);
        return Task.FromResult(document is null ? null : new SupportingDocumentItem(
            document.Id,
            document.OriginalFileName,
            document.ContentType,
            document.SizeBytes,
            document.UploadedAtUtc,
            null,
            document.Source,
            document.SenderEmail,
            document.Notes,
            document.Amount,
            document.Date,
            document.Status,
            document.BankTransactionId is not null ? SupportingDocumentTargetKind.BankTransaction
                : document.CashEntryId is not null ? SupportingDocumentTargetKind.CashEntry
                : null,
            document.BankTransactionId ?? document.CashEntryId,
            null,
            null,
            null));
    }

    public Task<SupportingDocumentFileContent?> OpenAsync(int id, CancellationToken ct = default)
    {
        Calls.Add($"open:{id}");
        return Task.FromResult<SupportingDocumentFileContent?>(null);
    }

    public Task<IReadOnlyList<SupportingDocumentItem>> ListPendingAsync(CancellationToken ct = default)
    {
        Calls.Add("pending");
        return Task.FromResult<IReadOnlyList<SupportingDocumentItem>>([]);
    }

    public Task<IReadOnlyList<SupportingDocumentItem>> ListForBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default)
    {
        Calls.Add($"bank:{bankTransactionId}");
        return Task.FromResult<IReadOnlyList<SupportingDocumentItem>>([]);
    }

    public Task<IReadOnlyList<SupportingDocumentItem>> ListForCashEntryAsync(
        int cashEntryId, CancellationToken ct = default)
    {
        Calls.Add($"cash:{cashEntryId}");
        return Task.FromResult<IReadOnlyList<SupportingDocumentItem>>([]);
    }

    public Task<IReadOnlyList<SupportingDocumentProposal>> ProposeAsync(int id, CancellationToken ct = default)
    {
        Calls.Add($"propose:{id}");
        return Task.FromResult<IReadOnlyList<SupportingDocumentProposal>>([]);
    }
}

internal sealed class FakeInboxSettings : IInboxSettings
{
    public bool IsEnabled { get; set; } = true;

    public string? AllowedSenders { get; set; }
}

internal sealed class FakeInboxSenderDirectory(Asocia.Tests.Members.UseCases.FakeMemberRepository members)
    : IInboxSenderDirectory
{
    public List<IReadOnlyCollection<Asocia.Core.Members.AppRole>> Requests { get; } = [];

    public Task<IReadOnlyList<InboxSenderMember>> ListActiveMembersWithAnyRoleAsync(
        IReadOnlyCollection<Asocia.Core.Members.AppRole> roles, CancellationToken ct = default)
    {
        Requests.Add(roles);
        return Task.FromResult<IReadOnlyList<InboxSenderMember>>(members.Members
            .Where(m => m.Email != null && m.LeftOn == null && m.Roles.Any(r => roles.Contains(r.Role)))
            .Select(m => new InboxSenderMember(m.Id, m.Email))
            .ToList());
    }
}

internal sealed class FakeInboxMonitor : IInboxMonitor
{
    public List<string> Events { get; } = [];

    public void Read(DateTime atUtc) => Events.Add("read");

    public void Failed(string errorCode, DateTime atUtc, Exception exception) =>
        Events.Add($"failed:{errorCode}");

    public void AttachmentIgnored(SupportingDocumentErrorCode code) => Events.Add($"ignored:{code}");

    public void ArchiveFailed(InboxFolder folder, Exception exception) => Events.Add($"archive-failed:{folder}");
}

internal sealed class FakeInboxClient : IInboxClient
{
    public List<InboxMessage> Messages { get; } = [];

    public List<(uint Uid, InboxFolder Folder)> Archived { get; } = [];

    public Exception? ConnectError { get; set; }

    public Exception? ArchiveError { get; set; }

    public int Connections { get; private set; }

    public Task<IInboxSession> ConnectAsync(CancellationToken ct = default)
    {
        Connections++;
        return ConnectError is null
            ? Task.FromResult<IInboxSession>(new Session(this))
            : Task.FromException<IInboxSession>(ConnectError);
    }

    private sealed class Session(FakeInboxClient owner) : IInboxSession
    {
        public Task<IReadOnlyList<InboxMessage>> FetchUnreadAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<InboxMessage>>([.. owner.Messages]);

        public Task ArchiveAsync(InboxMessage message, InboxFolder folder, CancellationToken ct = default)
        {
            if (owner.ArchiveError is { } error)
            {
                return Task.FromException(error);
            }

            owner.Archived.Add((message.Uid, folder));
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal sealed class FakeLedgerExportQueries : ILedgerExportQueryService
{
    public List<(DateOnly From, DateOnly To)> Calls { get; } = [];

    public List<LedgerCategoryItem> Categories { get; } = [];

    public List<LedgerExportBankRow> BankRows { get; } = [];

    public List<LedgerExportCashRow> CashRows { get; } = [];

    public Dictionary<int, IReadOnlyList<LedgerExportPaymentRow>> BankPayments { get; } = [];

    public Dictionary<int, LedgerExportPaymentRow> CashPayments { get; } = [];

    public Dictionary<int, string> BankDocumentNames { get; } = [];

    public Dictionary<int, string> CashDocumentNames { get; } = [];

    public Task<LedgerExportData> LoadAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        Calls.Add((from, to));
        return Task.FromResult(new LedgerExportData(
            Categories, BankRows, CashRows, BankPayments, CashPayments, BankDocumentNames, CashDocumentNames));
    }
}

// Todos los fakes de un scope, montados como el contenedor. Reutiliza
// FeesWorld (socios, cuotas y recibos) con el mismo FakeUnitOfWork, igual
// que los adaptadores EF comparten el contexto.
internal sealed class LedgerWorld
{
    public LedgerWorld()
    {
        Categories = new FakeLedgerCategoryRepository(UnitOfWork);
        Accounts = new FakeCashAccountRepository(UnitOfWork);
        Entries = new FakeCashMovementRepository(UnitOfWork);
        Rules = new FakeCategoryRuleRepository(UnitOfWork, Categories);
        Documents = new FakeSupportingDocumentRepository(UnitOfWork);
        DocumentQueries = new FakeSupportingDocumentQueries(Documents);
        InboxSenders = new FakeInboxSenderDirectory(Fees.Members);
    }

    public FeesWorld Fees { get; } = new();

    public FakeUnitOfWork UnitOfWork => Fees.UnitOfWork;

    public FakeLedgerCategoryRepository Categories { get; }

    public FakeLedgerCategoryQueries CategoryQueries { get; } = new();

    public FakeCashAccountRepository Accounts { get; }

    public FakeCashAccountQueries AccountQueries { get; } = new();

    public FakeCashMovementRepository Entries { get; }

    public FakeCashBookQueries CashBookQueries { get; } = new();

    public FakeChargeOrder ChargeOrder { get; } = new();

    public Asocia.Tests.Support.FakeTimeProvider Time => Fees.Time;

    public FakeLedgerBankTransactionRepository BankTransactions { get; } = new();

    public FakeCategoryRuleRepository Rules { get; }

    public FakeCategoryRuleQueries RuleQueries { get; } = new();

    public FakeSupportingDocumentRepository Documents { get; }

    public FakeSupportingDocumentQueries DocumentQueries { get; }

    public FakeDocumentStorage Storage { get; } = new();

    public SupportingDocumentOptions DocumentOptions { get; } = new();

    public FakeInboxClient InboxClient { get; } = new();

    public FakeInboxSettings InboxSettings { get; } = new();

    public FakeInboxSenderDirectory InboxSenders { get; }

    public FakeInboxMonitor InboxMonitor { get; } = new();

    public FakeLedgerExportQueries ExportQueries { get; } = new();

    public LedgerCategoryService LedgerCategoryService() =>
        new(Categories, CategoryQueries, UnitOfWork);

    public CashAccountService CashAccountService() =>
        new(Accounts, AccountQueries, UnitOfWork);

    public CashBookService CashBookService() =>
        new(
            Entries,
            Accounts,
            Categories,
            Fees.Charges,
            Fees.Members,
            CashBookQueries,
            UnitOfWork,
            Fees.FeeChargeService(),
            ChargeOrder,
            Time,
            Fees.ReceiptService());

    public CategorizationService CategorizationService() =>
        new(BankTransactions, Categories, Rules, RuleQueries, UnitOfWork, Time);

    public SupportingDocumentService SupportingDocumentService() =>
        new(Documents, BankTransactions, Entries, DocumentQueries, Storage, UnitOfWork, Time, DocumentOptions);

    public InboxProcessor InboxProcessor() =>
        new(SupportingDocumentService(), InboxClient, InboxSenders, InboxSettings, InboxMonitor, Time);

    public LedgerExportService LedgerExportService() => new(ExportQueries);
}
