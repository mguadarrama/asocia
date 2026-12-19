using System.Security.Cryptography;
using Asocia.Core.Common;

namespace Asocia.Core.Banking;

// Importa un extracto bancario sin duplicados (tarea 031):
// elige el parser con CanParse (el banco se detecta por el contenido),
// avisa si el fichero ya se importo con el mismo rango de fechas, busca o
// crea la cuenta por IBAN, calcula la huella de cada movimiento e inserta
// solo los nuevos, todo en una sola transaccion de IUnitOfWork. Los
// movimientos nuevos quedan como Unreviewed; la clasificacion es de la
// fase 2. El historial se reenvia a IBankStatementImportQueryService.
public sealed class BankStatementImporter(
    IEnumerable<IBankStatementParser> parsers,
    IBankImportRepository imports,
    IBankAccountRepository accounts,
    IBankMovementRepository movements,
    IBankStatementImportQueryService queries,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IBankStatementImporter
{
    public async Task<BankStatementImportResult> ImportAsync(
        Stream content,
        string fileName,
        int? selectedBankAccountId,
        int? importedByMemberId,
        CancellationToken cancellationToken = default,
        DateOnly? fromDate = null,
        DateOnly? toDate = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        // Un rango imposible no importa nada (tarea 046): el error de
        // validacion lo traduce la pagina.
        if (fromDate.HasValue && toDate.HasValue && fromDate.Value > toDate.Value)
        {
            return new BankStatementImportResult(BankStatementImportOutcome.InvalidDateRange);
        }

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

        // Un mismo fichero se puede importar varias veces con rangos de fecha
        // distintos (tarea 046), asi que el SHA256 no basta para decidir que
        // ya esta importado: solo se avisa si ademas coinciden los
        // movimientos saltados a cada lado, es decir, si el rango efectivo
        // sobre este fichero es el mismo.
        var skippedBeforeDate = fromDate.HasValue
            ? parsed.Transactions.Count(t => t.BookingDate < fromDate.Value)
            : 0;
        var skippedAfterDate = toDate.HasValue
            ? parsed.Transactions.Count(t => t.BookingDate > toDate.Value)
            : 0;

        var previousImports = await imports.ListByFileSha256Async(fileSha256, cancellationToken);
        var previousImport = previousImports.FirstOrDefault();
        var sameRangeImport = previousImports.FirstOrDefault(i =>
            i.SkippedBeforeDate == skippedBeforeDate && i.SkippedAfterDate == skippedAfterDate);

        // Todo en una sola transaccion: si algo falla a mitad (incluida la
        // creacion de la cuenta), no queda ningun movimiento a medias. Sin
        // CommitAsync, la transaccion se deshace al salir.
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        BankAccount? account;
        if (previousImport is not null)
        {
            account = await accounts.FindAsync(previousImport.BankAccountId, cancellationToken);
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
        // cambian por haber saltado dias fuera del rango (tarea 046).
        var fingerprints = BankStatementRules.ComputeFingerprints(
            parsed.AccountIban ?? account.Iban, parsed.Transactions);

        var considered = fingerprints
            .Where(f => !fromDate.HasValue || f.Transaction.BookingDate >= fromDate.Value)
            .Where(f => !toDate.HasValue || f.Transaction.BookingDate <= toDate.Value)
            .ToList();

        // La comprobacion de saldos se hace sobre todos los movimientos del
        // fichero (no solo los importados): es mas sencilla y mantiene el
        // comportamiento anterior cuando no se filtra por fecha. El aviso
        // puede referirse a la fila de un movimiento saltado, pero indica
        // igual que el extracto no cuadra.
        var balanceWarningRow = BankStatementRules.FirstIncoherentRow(parsed.Transactions);

        var wanted = considered.Select(f => f.Fingerprint).ToList();

        var known = new HashSet<string>(
            await movements.ListKnownFingerprintsAsync(account.Id, wanted, cancellationToken),
            StringComparer.Ordinal);

        var newTransactions = new List<BankTransaction>();
        foreach (var (parsedTransaction, fingerprint) in considered)
        {
            if (!known.Add(fingerprint))
            {
                continue;
            }

            newTransactions.Add(new BankTransaction
            {
                BankAccountId = account.Id,
                BookingDate = parsedTransaction.BookingDate,
                ValueDate = parsedTransaction.ValueDate,
                Movement = parsedTransaction.Movement,
                Details = parsedTransaction.Details,
                Amount = parsedTransaction.Amount,
                Balance = parsedTransaction.Balance,
                Fingerprint = fingerprint,
                Status = BankTransactionStatus.Unreviewed,
            });
        }

        // Reimportar el mismo fichero con el mismo rango no crea nada: se
        // avisa como ya importado (y la transaccion se deshace sin
        // confirmar). Importar otro rango del mismo fichero si puede añadir
        // movimientos (los que antes se saltaron) y, si no añade ninguno,
        // queda registrado como una importacion nueva con sus propios
        // contadores en lugar de confundirse con la anterior.
        if (sameRangeImport is not null && newTransactions.Count == 0)
        {
            return new BankStatementImportResult(
                BankStatementImportOutcome.AlreadyImported,
                Account: sameRangeImport.BankAccount,
                Import: sameRangeImport,
                NewRows: sameRangeImport.NewRows,
                DuplicateRows: sameRangeImport.DuplicateRows,
                SkippedBeforeDate: sameRangeImport.SkippedBeforeDate,
                SkippedAfterDate: sameRangeImport.SkippedAfterDate);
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
            SkippedAfterDate = skippedAfterDate,
        };

        import.NewRows = newTransactions.Count;
        import.DuplicateRows = considered.Count - newTransactions.Count;
        import.FirstBookingDate = considered.Count == 0
            ? null
            : considered.Min(f => f.Transaction.BookingDate);
        import.LastBookingDate = considered.Count == 0
            ? null
            : considered.Max(f => f.Transaction.BookingDate);

        imports.Add(import);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        foreach (var movement in newTransactions)
        {
            movement.ImportId = import.Id;
        }

        movements.AddRange(newTransactions);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new BankStatementImportResult(
            BankStatementImportOutcome.Imported,
            Account: account,
            Import: import,
            NewRows: import.NewRows,
            DuplicateRows: import.DuplicateRows,
            SkippedBeforeDate: import.SkippedBeforeDate,
            BalanceWarningRow: balanceWarningRow,
            SkippedAfterDate: import.SkippedAfterDate);
    }

    public Task<IReadOnlyList<BankStatementImportRow>> ListImportsAsync(
        CancellationToken cancellationToken = default) =>
        queries.ListImportsAsync(cancellationToken);

    private async Task<BankAccount?> ResolveAccountAsync(
        string? parsedIban,
        int? selectedBankAccountId,
        string parserKey,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(parsedIban))
        {
            var normalized = TransactionFingerprint.NormalizeIban(parsedIban);
            var account = await accounts.FindByIbanAsync(normalized, cancellationToken);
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
            accounts.Add(created);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return created;
        }

        if (selectedBankAccountId.HasValue)
        {
            return await accounts.FindAsync(selectedBankAccountId.Value, cancellationToken);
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
