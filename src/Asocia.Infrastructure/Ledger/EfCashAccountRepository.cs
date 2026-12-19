using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// ICashAccountRepository sobre el AsociaDbContext del scope.
public sealed class EfCashAccountRepository(AsociaDbContext db) : ICashAccountRepository
{
    public Task<CashAccount?> FindAsync(int cashAccountId, CancellationToken ct = default) =>
        db.CashAccounts.FirstOrDefaultAsync(a => a.Id == cashAccountId, ct);

    public Task<bool> NameExistsAsync(
        string name, int? exceptCashAccountId = null, CancellationToken ct = default) =>
        exceptCashAccountId is { } id
            ? db.CashAccounts.AnyAsync(a => a.Id != id && a.Name == name, ct)
            : db.CashAccounts.AnyAsync(a => a.Name == name, ct);

    public void Add(CashAccount account) => db.CashAccounts.Add(account);
}
