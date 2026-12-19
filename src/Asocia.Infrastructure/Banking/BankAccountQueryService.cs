using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// Lecturas de las cuentas bancarias (IBankAccountQueryService): listas con
// el IBAN enmascarado y la ficha completa, proyectadas y sin seguimiento.
public sealed class BankAccountQueryService(AsociaDbContext db) : IBankAccountQueryService
{
    public async Task<IReadOnlyList<BankAccountSummary>> ListAsync(CancellationToken ct = default) =>
        await ListSummariesAsync(db, ct);

    // Única lectura de la lista de cuentas (por nombre, con el IBAN
    // enmascarado y en una sola consulta). La reutilizan el listado de
    // movimientos (BankMovementService) y Revisar ingresos
    // (ReconciliationReviewQueryService) sobre su propio contexto.
    internal static async Task<List<BankAccountSummary>> ListSummariesAsync(
        AsociaDbContext db, CancellationToken ct)
    {
        var accounts = await db.BankAccounts
            .AsNoTracking()
            .OrderBy(a => a.DisplayName)
            .Select(a => new { a.Id, a.DisplayName, a.Iban })
            .ToListAsync(ct);

        return accounts
            .Select(a => new BankAccountSummary(a.Id, a.DisplayName, BankAccountDisplay.MaskIban(a.Iban)))
            .ToList();
    }

    public async Task<BankAccountDetails?> GetAsync(int accountId, CancellationToken ct = default) =>
        await db.BankAccounts
            .AsNoTracking()
            .Where(a => a.Id == accountId)
            .Select(a => new BankAccountDetails(
                a.Id, a.DisplayName, a.Iban, a.ParserKey, a.CreatedAtUtc))
            .FirstOrDefaultAsync(ct);
}
