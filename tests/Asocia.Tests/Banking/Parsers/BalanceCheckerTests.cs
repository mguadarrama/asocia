using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;

namespace Asocia.Tests.Banking.Parsers;

public sealed class BalanceCheckerTests
{
    // File order: newest first. 100 + 60 - 30 = 130.
    private static List<ParsedTransaction> Coherent() =>
    [
        new(4, new DateOnly(2027, 2, 28), new DateOnly(2027, 2, 28), "REBUT", "FACTURA", -30m, 130m),
        new(5, new DateOnly(2027, 2, 25), new DateOnly(2027, 2, 25), "TRASPAS", "QUOTA", 60m, 160m),
        new(6, new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 10), "TRASPAS", "QUOTA", 60m, 100m),
    ];

    [Fact]
    public void CoherentBalances_ReturnNull()
    {
        Assert.Null(BankStatementRules.FirstIncoherentRow(Coherent()));
    }

    [Fact]
    public void TamperedBalance_ReturnsItsRowNumber()
    {
        var rows = Coherent();
        rows[0] = rows[0] with { Balance = 131m };

        Assert.Equal(4, BankStatementRules.FirstIncoherentRow(rows));
    }

    [Fact]
    public void MissingBalances_AreSkipped()
    {
        var rows = Coherent();
        rows[1] = rows[1] with { Balance = null };

        Assert.Null(BankStatementRules.FirstIncoherentRow(rows));
    }

    [Fact]
    public void EmptyList_ReturnsNull()
    {
        Assert.Null(BankStatementRules.FirstIncoherentRow([]));
    }
}
