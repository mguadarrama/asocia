using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Parsers;

// Integration tests for CaixaBankXlsParser over the invented .xls fixture.
// The fixture lives in tests/Asocia.Tests/Fixtures/Banking/ and is generated
// by generate-caixabank-sample.ps1 (LibreOffice is only needed to regenerate
// it; the committed .xls is what these tests read).
public sealed class CaixaBankXlsParserTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static string FixturePath()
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

        return Path.Combine(dir.FullName, "tests", "Asocia.Tests", "Fixtures", "Banking", "caixabank-sample.xls");
    }

    private static ParsedStatement ParseSample()
    {
        using var stream = File.OpenRead(FixturePath());
        return new CaixaBankXlsParser().Parse(stream);
    }

    [Fact]
    public void ParsesSampleFile_Entirely()
    {
        var parsed = ParseSample();

        Assert.Equal("ES0000000000000000000000", parsed.AccountIban);
        Assert.Equal(15, parsed.Transactions.Count);

        Assert.Equal(
            new ParsedTransaction(
                4,
                new DateOnly(2027, 2, 28),
                new DateOnly(2027, 2, 28),
                "REBUT",
                "ASSEGURAN\u00c7A LOCAL",
                -132.50m,
                1178.20m),
            parsed.Transactions[0]);
        Assert.Equal(
            new ParsedTransaction(
                18,
                new DateOnly(2027, 1, 10),
                new DateOnly(2027, 1, 10),
                "TRANSF AL SEU FAVOR",
                "QUOTA 2027 SOCI 12",
                60m,
                1060m),
            parsed.Transactions[^1]);
    }

    [Fact]
    public void SampleBalances_AreCoherentRowByRow()
    {
        var parsed = ParseSample();

        // The file goes from newest to oldest: the balance of the previous
        // (older) row plus the current amount must equal the current balance.
        for (var i = 0; i < parsed.Transactions.Count - 1; i++)
        {
            var current = parsed.Transactions[i];
            var older = parsed.Transactions[i + 1];
            Assert.Equal(current.Balance, older.Balance + current.Amount);
        }
    }

    [Fact]
    public void DuplicateRows_BecomeTwoTransactions()
    {
        var parsed = ParseSample();

        var duplicates = parsed.Transactions
            .Where(t => t.Movement == "TRANSF AL SEU FAVOR" && t.Details == "QUOTA 2027 SOCI 112")
            .ToList();

        Assert.Equal(2, duplicates.Count);
        Assert.Equal(new DateOnly(2027, 2, 20), duplicates[0].BookingDate);
        Assert.Equal(new DateOnly(2027, 2, 20), duplicates[1].BookingDate);
        Assert.Equal(1250.70m, duplicates[0].Balance);
        Assert.Equal(1190.70m, duplicates[1].Balance);
    }

    [Fact]
    public void CanParse_ReturnsTrue_AndLeavesPositionAtZero()
    {
        using var stream = File.OpenRead(FixturePath());

        var result = new CaixaBankXlsParser().CanParse("moviments.xls", stream);

        Assert.True(result);
        Assert.Equal(0, stream.Position);
    }

    [Theory]
    [InlineData("moviments.xlsx", "PK\x03\x04 fake-xlsx")]
    [InlineData("documento.pdf", "%PDF-1.4 fake-pdf")]
    [InlineData("notas.txt", "Moviments del compte ES00 0000")]
    public void CanParse_ReturnsFalse_AndLeavesPositionAtZero(string fileName, string content)
    {
        using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes(content));
        stream.Position = 7;

        var result = new CaixaBankXlsParser().CanParse(fileName, stream);

        Assert.False(result);
        Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void Parse_NonXls_ThrowsNotRecognized()
    {
        using var stream = new MemoryStream(System.Text.Encoding.ASCII.GetBytes("hello"));

        var ex = Assert.Throws<BankStatementFormatException>(() => new CaixaBankXlsParser().Parse(stream));

        Assert.Equal(BankStatementErrorCode.NotRecognized, ex.ErrorCode);
    }

    [Fact]
    public void Parser_IsRegistered_InBankingServices()
    {
        using var factory = new AsociaWebFactory(_data.Path);

        var parser = factory.Services.GetRequiredService<IBankStatementParser>();

        Assert.Equal("caixabank", parser.Key);
    }
}
