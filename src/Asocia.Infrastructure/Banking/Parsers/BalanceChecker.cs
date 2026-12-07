using Asocia.Core.Banking;

namespace Asocia.Infrastructure.Banking.Parsers;

// Checks that running balances are coherent. The list comes in file order,
// which is newest first for CaixaBank and oldest first for Caixa
// d'Enginyers: the chain is coherent when it holds in either direction.
// Each row's balance must equal the previous (older) row's balance plus the
// row's own amount. Rows without balance are skipped, because Saldo is
// optional in CaixaBank.
public static class BalanceChecker
{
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
