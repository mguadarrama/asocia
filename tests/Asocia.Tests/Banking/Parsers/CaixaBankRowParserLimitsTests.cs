using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;

namespace Asocia.Tests.Banking.Parsers;

// Topes del parseo (punto 5 de la revisión): como mucho 50.000 movimientos
// y 64 columnas por fila, con BankStatementErrorCode.Other. Filas sintéticas,
// sin ficheros.
public sealed class CaixaBankRowParserLimitsTests
{
    private static readonly object?[] Headers = ["Data", "Data valor", "Moviment", "Més dades", "Import", "Saldo"];

    private static List<object?[]> Statement(params object?[][] rows) => rows.ToList();

    private static object?[] Row(params object?[] cells) => cells;

    private static List<object?[]> StatementRows(int movements)
    {
        var rows = new List<object?[]>
        {
            Row("Moviments del compte ES00 0000 0000 0000 0000 0000"),
            Row("Imports expressats en euros"),
            Headers,
        };
        for (var i = 0; i < movements; i++)
        {
            rows.Add(Row(new DateOnly(2027, 2, 20), new DateOnly(2027, 2, 20), "TRASPAS", "QUOTA", 60m, 60m));
        }

        return rows;
    }

    [Fact]
    public void FiftyThousandMovements_ParseFine()
    {
        var parsed = new CaixaBankRowParser().Parse(StatementRows(CaixaBankRowParser.MaxMovements));

        Assert.Equal(CaixaBankRowParser.MaxMovements, parsed.Transactions.Count);
    }

    [Fact]
    public void OverFiftyThousandMovements_ThrowsOther()
    {
        var ex = Assert.Throws<BankStatementFormatException>(
            () => new CaixaBankRowParser().Parse(StatementRows(CaixaBankRowParser.MaxMovements + 1)));

        Assert.Equal(BankStatementErrorCode.Other, ex.ErrorCode);
    }

    [Fact]
    public void RowWiderThan64Columns_ThrowsOther()
    {
        var wide = new object?[65];
        Array.Fill(wide, "");
        var rows = Statement(
            Row("Moviments del compte ES00 0000 0000 0000 0000 0000"),
            Row("Imports expressats en euros"),
            wide);

        var ex = Assert.Throws<BankStatementFormatException>(
            () => new CaixaBankRowParser().Parse(rows));

        Assert.Equal(BankStatementErrorCode.Other, ex.ErrorCode);
    }

    [Fact]
    public void RowsAfterEmptyRow_AreIgnored()
    {
        var rows = Statement(
            Row("Moviments del compte ES00 0000 0000 0000 0000 0000"),
            Row("Imports expressats en euros"),
            Headers,
            Row(new DateOnly(2027, 2, 20), new DateOnly(2027, 2, 20), "TRASPAS", "QUOTA", 60m, 60m),
            Row("", "", "", "", "", ""),
            Row(new DateOnly(2027, 2, 19), new DateOnly(2027, 2, 19), "TRASPAS", "BASURA TRAS HUECO", 60m, 0m));

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Single(parsed.Transactions);
        Assert.Equal("QUOTA", parsed.Transactions[0].Details);
    }
}
