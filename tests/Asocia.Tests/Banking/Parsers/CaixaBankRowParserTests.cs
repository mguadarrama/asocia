using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;

namespace Asocia.Tests.Banking.Parsers;

// Unit tests for CaixaBankRowParser: rows are built by hand, no files.
public sealed class CaixaBankRowParserTests
{
    // "M\u00e9s dades" = "Mes dades" with the Catalan accent.
    private static readonly object?[] Headers = ["Data", "Data valor", "Moviment", "M\u00e9s dades", "Import", "Saldo"];

    private static List<object?[]> Statement(params object?[][] rows) => rows.ToList();

    private static object?[] Row(object? booking, object? value, object? movement, object? details, object? amount, object? balance = null) =>
        [booking, value, movement, details, amount, balance];

    private static List<object?[]> SampleRows() =>
        Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000 (CCC: 0000-0000-00-0000000000)"],
            ["Imports expressats en euros"],
            Headers,
            Row(new DateTime(2027, 2, 28), new DateTime(2027, 2, 28), "REBUT", "FACTURA AIGUA", -132.50, 1178.20),
            Row(new DateTime(2027, 2, 25), new DateTime(2027, 2, 25), "TRANSFER IMMEDIATA", "MARTA PUIG SOLER", 60.0, 1310.70));

    [Fact]
    public void ParsesTitleHeadersAndRows()
    {
        var parsed = new CaixaBankRowParser().Parse(SampleRows());

        Assert.Equal("ES0000000000000000000000", parsed.AccountIban);
        Assert.Equal(2, parsed.Transactions.Count);
        Assert.Equal(
            new ParsedTransaction(4, new DateOnly(2027, 2, 28), new DateOnly(2027, 2, 28), "REBUT", "FACTURA AIGUA", -132.50m, 1178.20m),
            parsed.Transactions[0]);
        Assert.Equal(
            new ParsedTransaction(5, new DateOnly(2027, 2, 25), new DateOnly(2027, 2, 25), "TRANSFER IMMEDIATA", "MARTA PUIG SOLER", 60m, 1310.70m),
            parsed.Transactions[1]);
    }

    [Fact]
    public void HeadersInAnyOrder_AreReadByName()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            ["Saldo", "Import", "M\u00e9s dades", "Moviment", "Data valor", "Data"],
            ["1178.20", "-132.50", "FACTURA AIGUA", "REBUT", "28/02/2027", "28/02/2027"]);

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Single(parsed.Transactions);
        Assert.Equal(
            new ParsedTransaction(4, new DateOnly(2027, 2, 28), new DateOnly(2027, 2, 28), "REBUT", "FACTURA AIGUA", -132.50m, 1178.20m),
            parsed.Transactions[0]);
    }

    [Fact]
    public void NumericAndTextCells_GiveSameResult()
    {
        var numeric = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row(new DateTime(2027, 2, 28), new DateTime(2022, 11, 10).ToOADate(), "REBUT", "FACTURA AIGUA", -132.5, 1178.2),
            Row(new DateTime(2027, 1, 10), new DateTime(2027, 1, 10), "TRANSF AL SEU FAVOR", "QUOTA 2027 SOCI 12", 60, 1060));

        var text = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row("28/02/2027", "10/11/2022", "REBUT", "FACTURA AIGUA", "-132,50", "1.178,20"),
            Row("10/01/2027", "10/01/2027", "TRANSF AL SEU FAVOR", "QUOTA 2027 SOCI 12", "60", "1060"));

        var fromNumeric = new CaixaBankRowParser().Parse(numeric);
        var fromText = new CaixaBankRowParser().Parse(text);

        Assert.Equal(fromNumeric.AccountIban, fromText.AccountIban);
        Assert.Equal(fromNumeric.Transactions, fromText.Transactions);
        Assert.Equal(new DateOnly(2022, 11, 10), fromText.Transactions[0].ValueDate);
    }

    [Fact]
    public void MissingImportColumn_ThrowsMissingColumn()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            ["Data", "Data valor", "Moviment", "M\u00e9s dades", "Saldo"]);

        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankRowParser().Parse(rows));

        Assert.Equal(BankStatementErrorCode.MissingColumn, ex.ErrorCode);
        Assert.Equal(3, ex.RowNumber);
    }

    [Fact]
    public void MissingDetailsColumn_ThrowsMissingColumn()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            ["Data", "Data valor", "Moviment", "Import", "Saldo"]);

        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankRowParser().Parse(rows));

        Assert.Equal(BankStatementErrorCode.MissingColumn, ex.ErrorCode);
        Assert.Equal(3, ex.RowNumber);
    }

    [Fact]
    public void MissingBalanceColumn_IsOptional()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            ["Data", "Data valor", "Moviment", "M\u00e9s dades", "Import"],
            Row("28/02/2027", "28/02/2027", "REBUT", "FACTURA AIGUA", "-132,50"));

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Single(parsed.Transactions);
        Assert.Null(parsed.Transactions[0].Balance);
    }

    [Fact]
    public void BadDate_InRow7_ThrowsWithRowNumber()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row("28/02/2027", "28/02/2027", "REBUT", "FACTURA AIGUA", "-132,50", "1178,20"),
            Row("25/02/2027", "25/02/2027", "TRASPAS", "QUOTA 2027", "60", "1310,70"),
            Row("20/02/2027", "20/02/2027", "TRASPAS", "QUOTA 2027", "60", "1370,70"),
            Row("32/13/2027", "20/02/2027", "TRASPAS", "QUOTA 2027", "60", "1430,70"));

        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankRowParser().Parse(rows));

        Assert.Equal(BankStatementErrorCode.InvalidDate, ex.ErrorCode);
        Assert.Equal(7, ex.RowNumber);
    }

    [Fact]
    public void BadAmount_ThrowsInvalidAmount()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row("28/02/2027", "28/02/2027", "REBUT", "FACTURA AIGUA", "dotze", "1178,20"));

        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankRowParser().Parse(rows));

        Assert.Equal(BankStatementErrorCode.InvalidAmount, ex.ErrorCode);
        Assert.Equal(4, ex.RowNumber);
    }

    [Fact]
    public void StopsAtFirstEmptyRow()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row("28/02/2027", "28/02/2027", "REBUT", "FACTURA AIGUA", "-132,50", "1178,20"),
            [null, null, null, null, null, null],
            Row("25/02/2027", "25/02/2027", "TRASPAS", "QUOTA 2027", "60", "1310,70"));

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Single(parsed.Transactions);
    }

    [Fact]
    public void TrimsMovementAndDetails_WithoutNormalizing()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row("28/02/2027", "28/02/2027", "  REBUT  ", "  QUOTA  2027  ", "60", "1060"));

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Equal("REBUT", parsed.Transactions[0].Movement);
        Assert.Equal("QUOTA  2027", parsed.Transactions[0].Details);
    }

    [Fact]
    public void Iban_IsNormalizedUppercaseWithoutSpaces()
    {
        var rows = Statement(
            ["Moviments del compte es00 0000 0000 0000 0000 0000 (CCC: 0000-0000-00-0000000000)"],
            ["Imports expressats en euros"],
            Headers);

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Equal("ES0000000000000000000000", parsed.AccountIban);
        Assert.Empty(parsed.Transactions);
    }

    [Fact]
    public void FirstRowWithoutPrefix_ThrowsNotRecognized()
    {
        var rows = Statement(
            ["Balance del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers);

        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankRowParser().Parse(rows));

        Assert.Equal(BankStatementErrorCode.NotRecognized, ex.ErrorCode);
        Assert.Equal(1, ex.RowNumber);
    }

    [Fact]
    public void EmptyRows_ThrowEmptyStatement()
    {
        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankRowParser().Parse([]));

        Assert.Equal(BankStatementErrorCode.EmptyStatement, ex.ErrorCode);
    }

    [Fact]
    public void DuplicateRows_BecomeTwoTransactions()
    {
        var rows = Statement(
            ["Moviments del compte ES00 0000 0000 0000 0000 0000"],
            ["Imports expressats en euros"],
            Headers,
            Row("20/02/2027", "20/02/2027", "TRANSF AL SEU FAVOR", "QUOTA 2027 SOCI 112", "60", "1250,70"),
            Row("20/02/2027", "20/02/2027", "TRANSF AL SEU FAVOR", "QUOTA 2027 SOCI 112", "60", "1190,70"));

        var parsed = new CaixaBankRowParser().Parse(rows);

        Assert.Equal(2, parsed.Transactions.Count);
        Assert.Equal(4, parsed.Transactions[0].RowNumber);
        Assert.Equal(5, parsed.Transactions[1].RowNumber);
        Assert.Equal(1250.70m, parsed.Transactions[0].Balance);
        Assert.Equal(1190.70m, parsed.Transactions[1].Balance);
    }
}
