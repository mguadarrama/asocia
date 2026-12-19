using Asocia.Core.Common;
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

// Todos los fakes de un scope, montados como el contenedor. Reutiliza
// FeesWorld (socios, cuotas y recibos) con el mismo FakeUnitOfWork, igual
// que los adaptadores EF comparten el contexto.
internal sealed class LedgerWorld
{
    public LedgerWorld()
    {
        Categories = new FakeLedgerCategoryRepository(UnitOfWork);
        Accounts = new FakeCashAccountRepository(UnitOfWork);
    }

    public FeesWorld Fees { get; } = new();

    public FakeUnitOfWork UnitOfWork => Fees.UnitOfWork;

    public FakeLedgerCategoryRepository Categories { get; }

    public FakeLedgerCategoryQueries CategoryQueries { get; } = new();

    public FakeCashAccountRepository Accounts { get; }

    public FakeCashAccountQueries AccountQueries { get; } = new();

    public LedgerCategoryService LedgerCategoryService() =>
        new(Categories, CategoryQueries, UnitOfWork);

    public CashAccountService CashAccountService() =>
        new(Accounts, AccountQueries, UnitOfWork);
}
