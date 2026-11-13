using Asocia.Core.Banking;

namespace Asocia.Infrastructure.Banking.Parsers;

// Checks that running balances are coherent. Transactions come in file order
// (newest first): each row's balance must equal the previous (older) row's
// balance plus the row's own amount. Rows without balance are skipped,
// because Saldo is optional.
public static class BalanceChecker
{
    // Null when every balance is coherent, otherwise the RowNumber of the
    // first row (in file order) whose balance does not follow from the
    // previous row.
    public static int? FirstIncoherentRow(IReadOnlyList<ParsedTransaction> transactions)
    {
        ArgumentNullException.ThrowIfNull(transactions);

        for (var i = 0; i + 1 < transactions.Count; i++)
        {
            var newer = transactions[i];
            var older = transactions[i + 1];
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
