using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Lecturas de las cajas de efectivo: listado con saldo y ficha.
public sealed class CashAccountQueryService(AsociaDbContext db) : ICashAccountQueryService
{
    public async Task<IReadOnlyList<CashAccountRow>> ListAsync(
        CancellationToken ct = default)
    {
        var accounts = await db.CashAccounts
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .ToListAsync(ct);

        // Una sola consulta para el saldo de todas las cajas.
        var sums = await db.CashEntries
            .AsNoTracking()
            .GroupBy(e => e.CashAccountId)
            .Select(g => new { CashAccountId = g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(r => r.CashAccountId, r => r.Sum, ct);

        return accounts
            .Select(a => new CashAccountRow(
                CashAccountItem.From(a),
                a.OpeningBalance + sums.GetValueOrDefault(a.Id)))
            .ToList();
    }

    public async Task<CashAccountItem?> GetAsync(
        int id, CancellationToken ct = default)
    {
        var account = await db.CashAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct);
        return account is null ? null : CashAccountItem.From(account);
    }
}
