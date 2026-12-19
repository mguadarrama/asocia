using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// IBankImportRepository sobre el AsociaDbContext del scope.
public sealed class EfBankImportRepository(AsociaDbContext db) : IBankImportRepository
{
    public async Task<IReadOnlyList<BankStatementImport>> ListByFileSha256Async(
        string fileSha256, CancellationToken ct = default) =>
        await db.BankStatementImports
            .AsNoTracking()
            .Include(i => i.BankAccount)
            .Where(i => i.FileSha256 == fileSha256)
            .OrderBy(i => i.Id)
            .ToListAsync(ct);

    public void Add(BankStatementImport import) => db.BankStatementImports.Add(import);
}
