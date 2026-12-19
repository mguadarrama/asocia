using System.Text;
using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;

namespace Asocia.Tests.Banking.Parsers;

// Tests del extracto de Caixa d'Enginyers: el fichero es HTML en
// windows-1252 con extensión .xls. Todos los datos son inventados.
public sealed class CaixaEnginyersHtmlParserTests
{
    private static readonly (DateOnly, DateOnly, string, decimal)[] Movements =
    [
        (new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 30), "TRANSF CTE DE: NÚRIA SERRA MAS", 60m),
        (new DateOnly(2027, 1, 31), new DateOnly(2027, 1, 31), "COMISSIÓ MANTENIMENT: QUOTA TRIMESTRE", -1234.56m),
        (new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 3), "ABONAMENT INTERESSOS", 2500m),
    ];

    private static ParsedStatement ParseSample() =>
        Parse(CaixaEnginyersSample.Build(1000m, Movements));

    private static ParsedStatement Parse(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return new CaixaEnginyersHtmlParser().Parse(stream);
    }

    private static MemoryStream FixtureStream(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Asocia.slnx")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException("No se encontro la raiz del repositorio (Asocia.slnx).");
        }

        return new MemoryStream(
            File.ReadAllBytes(Path.Combine(dir.FullName, "tests", "Asocia.Tests", "Fixtures", "Banking", name)),
            writable: false);
    }

    [Fact]
    public void Parses_Iban_Dates_Amounts_AndConcept()
    {
        var parsed = ParseSample();

        Assert.Equal(CaixaEnginyersSample.Iban, parsed.AccountIban);
        Assert.Equal(3, parsed.Transactions.Count);

        Assert.Equal(
            new ParsedTransaction(
                8,
                new DateOnly(2027, 1, 5),
                new DateOnly(2027, 1, 30),
                "TRANSF CTE DE",
                "NÚRIA SERRA MAS",
                60m,
                1060m),
            parsed.Transactions[0]);

        Assert.Equal(
            new ParsedTransaction(
                9,
                new DateOnly(2027, 1, 31),
                new DateOnly(2027, 1, 31),
                "COMISSIÓ MANTENIMENT",
                "QUOTA TRIMESTRE",
                -1234.56m,
                -174.56m),
            parsed.Transactions[1]);

        Assert.Equal(
            new ParsedTransaction(
                10,
                new DateOnly(2027, 2, 1),
                new DateOnly(2027, 2, 3),
                "ABONAMENT",
                "INTERESSOS",
                2500m,
                2325.44m),
            parsed.Transactions[2]);
    }

    [Fact]
    public void KeepsFileOrder_OldestFirst_AndCoherentBalances()
    {
        var parsed = ParseSample();

        Assert.True(parsed.Transactions[0].BookingDate < parsed.Transactions[^1].BookingDate);
        Assert.Null(BankStatementRules.FirstIncoherentRow(parsed.Transactions));
    }

    [Fact]
    public void CanParse_AcceptsItsFormat_AndLeavesPositionAtZero()
    {
        using var stream = new MemoryStream(CaixaEnginyersSample.Build(1000m, Movements));
        stream.Position = 11;

        Assert.True(new CaixaEnginyersHtmlParser().CanParse("extracte.xls", stream));
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void CanParse_RejectsCaixaBankFile_AndCaixaBankRejectsThisOne()
    {
        using var caixaBank = FixtureStream("caixabank-sample.xls");
        Assert.False(new CaixaEnginyersHtmlParser().CanParse("moviments.xls", caixaBank));
        Assert.Equal(0, caixaBank.Position);

        using var enginyers = new MemoryStream(CaixaEnginyersSample.Build(1000m, Movements));
        Assert.False(new CaixaBankXlsParser().CanParse("extracte.xls", enginyers));
        Assert.Equal(0, enginyers.Position);
    }

    [Fact]
    public void CanParse_RejectsPlainText_AndMissingHeaders()
    {
        using var text = new MemoryStream(Encoding.ASCII.GetBytes("hola, això no és cap extracte"));
        Assert.False(new CaixaEnginyersHtmlParser().CanParse("notes.xls", text));

        var withoutHeader = Encoding.ASCII.GetBytes(
            CaixaEnginyersSample.Html([]).Replace("DATA D'OPERACIÓ", "DATA"));
        using var stream = new MemoryStream(withoutHeader);
        Assert.False(new CaixaEnginyersHtmlParser().CanParse("extracte.xls", stream));
    }

    [Fact]
    public void Parse_MissingMovementHeader_ThrowsMissingColumn()
    {
        var html = CaixaEnginyersSample.Html([])
            .Replace("DATA D'OPERACIÓ", "DATA");
        var ex = Assert.Throws<BankStatementFormatException>(() => Parse(Encoding.ASCII.GetBytes(html)));

        Assert.Equal(BankStatementErrorCode.MissingColumn, ex.ErrorCode);
    }

    [Fact]
    public void Parse_MissingIban_ThrowsMissingColumn()
    {
        var html = CaixaEnginyersSample.Html([])
            .Replace("Número de compte", "Compte");
        var ex = Assert.Throws<BankStatementFormatException>(() => Parse(Encoding.ASCII.GetBytes(html)));

        Assert.Equal(BankStatementErrorCode.MissingColumn, ex.ErrorCode);
    }

    [Fact]
    public void Parse_InvalidDate_ReportsRow()
    {
        var rows = new[]
        {
            new[] { "31/13/2027", "TRANSF CTE DE: NÚRIA SERRA MAS", "05/01/2027", "60,00", "1.060,00" },
        };
        var ex = Assert.Throws<BankStatementFormatException>(
            () => Parse(CaixaEnginyersSample.BuildWithBalances(rows)));

        Assert.Equal(BankStatementErrorCode.InvalidDate, ex.ErrorCode);
        Assert.Equal(8, ex.RowNumber);
    }

    [Fact]
    public void Parse_InvalidAmount_ReportsRow()
    {
        var rows = new[]
        {
            new[] { "05/01/2027", "TRANSF CTE DE: NÚRIA SERRA MAS", "05/01/2027", "seixanta", "1.060,00" },
        };
        var ex = Assert.Throws<BankStatementFormatException>(
            () => Parse(CaixaEnginyersSample.BuildWithBalances(rows)));

        Assert.Equal(BankStatementErrorCode.InvalidAmount, ex.ErrorCode);
        Assert.Equal(8, ex.RowNumber);
    }

    [Fact]
    public void Parse_IncoherentBalance_ReportsTheRow()
    {
        var rows = new[]
        {
            new[] { "05/01/2027", "TRANSF CTE DE: NÚRIA SERRA MAS", "05/01/2027", "60,00", "1.060,00" },
            new[] { "06/01/2027", "COMISSIÓ MANTENIMENT: QUOTA", "06/01/2027", "-10,00", "1.090,00" },
        };
        var ex = Assert.Throws<BankStatementFormatException>(
            () => Parse(CaixaEnginyersSample.BuildWithBalances(rows)));

        Assert.Equal(BankStatementErrorCode.Other, ex.ErrorCode);
        Assert.Equal(9, ex.RowNumber);
    }
}
