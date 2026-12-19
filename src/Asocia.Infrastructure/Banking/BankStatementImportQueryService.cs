using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// Historial de importaciones, ya proyectado para la tabla (adaptador de
// lectura de IBankStatementImportQueryService).
public sealed class BankStatementImportQueryService(AsociaDbContext db) : IBankStatementImportQueryService
{
    public async Task<IReadOnlyList<BankStatementImportRow>> ListImportsAsync(
        CancellationToken ct = default)
    {
        // Proyectado: nunca se cargan las entidades ni sus movimientos. El
        // nombre de quien importó se compone en memoria porque FullName es una
        // propiedad calculada que SQLite no puede traducir.
        var rows = await db.BankStatementImports
            .AsNoTracking()
            .OrderByDescending(i => i.ImportedAtUtc)
            .Select(i => new
            {
                i.ImportedAtUtc,
                i.OriginalFileName,
                Importer = db.Members
                    .Where(m => m.Id == i.ImportedByMemberId)
                    .Select(m => new { m.FirstName, m.LastName })
                    .FirstOrDefault(),
                Account = i.BankAccount == null ? "" : i.BankAccount.DisplayName,
                i.TotalRows,
                i.NewRows,
                i.DuplicateRows,
                i.SkippedBeforeDate,
                i.SkippedAfterDate,
            })
            .ToListAsync(ct);

        return rows
            .Select(i => new BankStatementImportRow(
                i.ImportedAtUtc,
                i.OriginalFileName,
                i.Importer is null
                    ? null
                    : $"{i.Importer.FirstName} {i.Importer.LastName}".Trim(),
                i.Account,
                i.TotalRows,
                i.NewRows,
                i.DuplicateRows,
                i.SkippedBeforeDate,
                i.SkippedAfterDate))
            .ToList();
    }
}
