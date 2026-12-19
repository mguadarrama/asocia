namespace Asocia.Core.Banking;

// Reglas puras de la importación de extractos, sin base de datos: la huella
// de cada movimiento dentro del fichero y la coherencia de los saldos.
public static class BankStatementRules
{
    // La huella incluye el IBAN de la cuenta, asi que el mismo movimiento en
    // dos cuentas distintas no colisiona. "n" cuenta las repeticiones de la
    // misma combinacion dentro de este fichero, en su orden (tarea 031).
    public static IReadOnlyList<(ParsedTransaction Transaction, string Fingerprint)> ComputeFingerprints(
        string iban,
        IReadOnlyList<ParsedTransaction> transactions)
    {
        ArgumentNullException.ThrowIfNull(iban);
        ArgumentNullException.ThrowIfNull(transactions);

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

    // Checks that running balances are coherent. The list comes in file
    // order, which is newest first for CaixaBank and oldest first for Caixa
    // d'Enginyers: the chain is coherent when it holds in either direction.
    // Each row's balance must equal the previous (older) row's balance plus
    // the row's own amount. Rows without balance are skipped, because Saldo
    // is optional in CaixaBank.
    //
    // Null when every balance is coherent, otherwise the RowNumber of the
    // row whose balance does not follow from the previous one. The
    // direction is inferred from the dates (when the first row is older
    // than the last one) and, if neither direction holds, the row is
    // reported using the inferred one.
    public static int? FirstIncoherentRow(IReadOnlyList<ParsedTransaction> transactions)
    {
        ArgumentNullException.ThrowIfNull(transactions);

        var oldestFirst = transactions.Count > 1
            && transactions[0].BookingDate < transactions[^1].BookingDate;

        var preferred = FirstIncoherent(transactions, oldestFirst);
        if (preferred is null)
        {
            return null;
        }

        return FirstIncoherent(transactions, !oldestFirst) is null ? null : preferred;
    }

    private static int? FirstIncoherent(
        IReadOnlyList<ParsedTransaction> transactions, bool oldestFirst)
    {
        for (var i = 0; i + 1 < transactions.Count; i++)
        {
            var older = oldestFirst ? transactions[i] : transactions[i + 1];
            var newer = oldestFirst ? transactions[i + 1] : transactions[i];
            if (newer.Balance is null || older.Balance is null)
            {
                continue;
            }

            if (newer.Balance != older.Balance + newer.Amount)
            {
                return newer.RowNumber;
            }
        }

        return null;
    }
}
