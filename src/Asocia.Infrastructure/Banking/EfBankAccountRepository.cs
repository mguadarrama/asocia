using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// IBankAccountRepository sobre el AsociaDbContext del scope.
public sealed class EfBankAccountRepository(AsociaDbContext db) : IBankAccountRepository
{
    public async Task<BankAccount?> FindAsync(int accountId, CancellationToken ct = default) =>
        await db.BankAccounts.FindAsync([accountId], ct);

    public Task<BankAccount?> FindByIbanAsync(string normalizedIban, CancellationToken ct = default) =>
        db.BankAccounts.FirstOrDefaultAsync(a => a.Iban == normalizedIban, ct);

    public void Add(BankAccount account) => db.BankAccounts.Add(account);
}
