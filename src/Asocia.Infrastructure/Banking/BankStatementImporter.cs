using System.Security.Cryptography;
using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking;

// Importa un extracto bancario sin duplicados (tarea 031):
// elige el parser con CanParse, avisa si el fichero ya se importo, busca o
// crea la cuenta por IBAN, calcula la huella de cada movimiento e inserta
// solo los nuevos, todo en una sola transaccion. Los movimientos nuevos
// quedan como Unreviewed; la clasificacion es de la fase 2.
public sealed class BankStatementImporter(
    AsociaDbContext db,
    IEnumerable<IBankStatementParser> parsers,
    TimeProvider time) : IBankStatementImporter
{
    public async Task<BankStatementImportResult> ImportAsync(
        Stream content,
        string fileName,
        int? selectedBankAccountId,
        int? importedByMemberId,
        CancellationToken cancellationToken = default,
        DateOnly? fromDate = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var bytes = await ReadAllAsync(content, cancellationToken);
        var fileSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        var parser = parsers.FirstOrDefault(p =>
        {
            using var probe = new MemoryStream(bytes, writable: false);
            return p.CanParse(fileName, probe);
        });

        if (parser is null)
        {
            return new BankStatementImportResult(
                BankStatementImportOutcome.FormatError,
                ErrorCode: BankStatementErrorCode.NotRecognized);
        }

        ParsedStatement parsed;
        try
        {
            using var parseStream = new MemoryStream(bytes, writable: false);
            parsed = parser.Parse(parseStream);
        }
        catch (BankStatementFormatException ex)
        {
            return new BankStatementImportResult(
                BankStatementImportOutcome.FormatError,
                ErrorCode: ex.ErrorCode,
                ErrorRow: ex.RowNumber);
        }

        var existingImport = await db.BankStatementImports
            .AsNoTracking()
            .Include(i => i.BankAccount)
            .FirstOrDefaultAsync(i => i.FileSha256 == fileSha256, cancellationToken);

        // Todo en una sola transaccion: si algo falla a mitad (incluida la
        // creacion de la cuenta), no queda ningun movimiento a medias.
        await using var dbTransaction = await db.Database.BeginTransactionAsync(cancellationToken);

        BankAccount? account;
        if (existingImport is not null)
        {
            account = await db.BankAccounts.FindAsync([existingImport.BankAccountId], cancellationToken);
        }
        else
        {
            account = await ResolveAccountAsync(parsed.AccountIban, selectedBankAccountId, parser.Key, cancellationToken);
        }

        if (account is null)
        {
            return new BankStatementImportResult(BankStatementImportOutcome.AccountRequired);
        }

        // La huella usa el contador "n" de ocurrencias dentro del fichero
        // (tarea 031). Se calcula sobre TODOS los movimientos antes de
        // filtrar por fecha, asi las huellas de los que si se importan no
        // cambian por haber saltado dias anteriores.
        var fingerprints = ComputeFingerprints(parsed.AccountIban ?? account.Iban, parsed.Transactions);

        var considered = fromDate.HasValue
            ? fingerprints.Where(f => f.Transaction.BookingDate >= fromDate.Value).ToList()
            : fingerprints;
        var skippedBeforeDate = fingerprints.Count - considered.Count;

        // La comprobacion de saldos se hace sobre todos los movimientos del
        // fichero (no solo los importados): es mas sencilla y mantiene el
        // comportamiento anterior cuando no se filtra por fecha. El aviso
        // puede referirse a la fila de un movimiento saltado, pero indica
        // igual que el extracto no cuadra.
        var balanceWarningRow = BalanceChecker.FirstIncoherentRow(parsed.Transactions);

        var wanted = considered.Select(f => f.Fingerprint).ToList();

        var known = new HashSet<string>(
            await db.BankTransactions
                .Where(t => t.BankAccountId == account.Id && wanted.Contains(t.Fingerprint))
                .Select(t => t.Fingerprint)
                .ToListAsync(cancellationToken),
            StringComparer.Ordinal);

        var newTransactions = new List<BankTransaction>();
        foreach (var (transaction, fingerprint) in considered)
        {
            if (!known.Add(fingerprint))
            {
                continue;
            }

            newTransactions.Add(new BankTransaction
            {
                BankAccountId = account.Id,
                BookingDate = transaction.BookingDate,
                ValueDate = transaction.ValueDate,
                Movement = transaction.Movement,
                Details = transaction.Details,
                Amount = transaction.Amount,
                Balance = transaction.Balance,
                Fingerprint = fingerprint,
                Status = BankTransactionStatus.Unreviewed,
            });
        }

        // Reimportar sin nada nuevo que añadir (el mismo fichero con la
        // misma fecha, o sin filtro tras una importacion completa) no crea
        // nada: se avisa como ya importado. En cambio, importar sin fecha
        // un fichero que antes se importo con fecha si crea los movimientos
        // que entonces se saltaron.
        if (existingImport is not null && newTransactions.Count == 0)
        {
            await dbTransaction.RollbackAsync(cancellationToken);
            return new BankStatementImportResult(
                BankStatementImportOutcome.AlreadyImported,
                Account: existingImport.BankAccount,
                Import: existingImport,
                NewRows: existingImport.NewRows,
                DuplicateRows: existingImport.DuplicateRows,
                SkippedBeforeDate: existingImport.SkippedBeforeDate);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = Path.GetFileName(fileName),
            FileSha256 = fileSha256,
            ImportedAtUtc = now,
            ImportedByMemberId = importedByMemberId,
            TotalRows = parsed.Transactions.Count,
            SkippedBeforeDate = skippedBeforeDate,
        };

        import.NewRows = newTransactions.Count;
        import.DuplicateRows = considered.Count - newTransactions.Count;
        import.FirstBookingDate = considered.Count == 0
            ? null
            : considered.Min(f => f.Transaction.BookingDate);
        import.LastBookingDate = considered.Count == 0
            ? null
            : considered.Max(f => f.Transaction.BookingDate);

        // Todo en una sola transaccion: si algo falla a mitad, no queda
        // ningun movimiento a medias.
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync(cancellationToken);

        foreach (var movement in newTransactions)
        {
            movement.ImportId = import.Id;
            db.BankTransactions.Add(movement);
        }

        await db.SaveChangesAsync(cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);

        return new BankStatementImportResult(
            BankStatementImportOutcome.Imported,
            Account: account,
            Import: import,
            NewRows: import.NewRows,
            DuplicateRows: import.DuplicateRows,
            SkippedBeforeDate: import.SkippedBeforeDate,
            BalanceWarningRow: balanceWarningRow);
    }

    // La huella incluye el IBAN de la cuenta, asi que el mismo movimiento en
    // dos cuentas distintas no colisiona. "n" cuenta las repeticiones de la
    // misma combinacion dentro de este fichero, en su orden.
    private static List<(ParsedTransaction Transaction, string Fingerprint)> ComputeFingerprints(
        string iban,
        IReadOnlyList<ParsedTransaction> transactions)
    {
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<(ParsedTransaction, string)>(transactions.Count);
        foreach (var transaction in transactions)
        {
            var key = string.Join(
                "|",
                TransactionFingerprint.NormalizeIban(iban),
                transaction.BookingDate.ToString("yyyy-MM-dd"),
                transaction.ValueDate.ToString("yyyy-MM-dd"),
                TransactionFingerprint.ToCents(transaction.Amount),
                transaction.Balance.HasValue
                    ? TransactionFingerprint.ToCents(transaction.Balance.Value).ToString()
                    : string.Empty,
                TransactionFingerprint.Normalize(transaction.Movement),
                TransactionFingerprint.Normalize(transaction.Details));

            occurrences.TryGetValue(key, out var occurrence);
            occurrences[key] = occurrence + 1;

            result.Add((transaction, TransactionFingerprint.Compute(
                iban,
                transaction.BookingDate,
                transaction.ValueDate,
                transaction.Amount,
                transaction.Balance,
                transaction.Movement,
                transaction.Details,
                occurrence)));
        }

        return result;
    }

    private async Task<BankAccount?> ResolveAccountAsync(
        string? parsedIban,
        int? selectedBankAccountId,
        string parserKey,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(parsedIban))
        {
            var normalized = TransactionFingerprint.NormalizeIban(parsedIban);
            var account = await db.BankAccounts
                .FirstOrDefaultAsync(a => a.Iban == normalized, cancellationToken);
            if (account is not null)
            {
                return account;
            }

            var created = new BankAccount
            {
                DisplayName = normalized[^4..],
                Iban = normalized,
                ParserKey = parserKey,
                CreatedAtUtc = time.GetUtcNow().UtcDateTime,
            };
            db.BankAccounts.Add(created);
            await db.SaveChangesAsync(cancellationToken);
            return created;
        }

        if (selectedBankAccountId.HasValue)
        {
            return await db.BankAccounts.FindAsync([selectedBankAccountId.Value], cancellationToken);
        }

        return null;
    }

    private static async Task<byte[]> ReadAllAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content.CanSeek)
        {
            content.Position = 0;
        }

        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }
}
