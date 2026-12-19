using Asocia.Core.Banking;
using Asocia.Infrastructure.Banking.Parsers;
using Xunit.Abstractions;

namespace Asocia.Tests.Banking.Parsers;

// Optional test over a REAL statement (local only, never in CI).
// It only runs when ASOCIA_REAL_STATEMENT points to a file; otherwise it is
// skipped. It prints totals only: never concepts, names, amounts or the IBAN.
// The orchestrator runs this test locally; subagents never look for the file.
public sealed class CaixaBankRealStatementTests(ITestOutputHelper output)
{
    [Fact]
    public void RealStatement_ParsesWithoutErrors()
    {
        var path = Environment.GetEnvironmentVariable("ASOCIA_REAL_STATEMENT");
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            // xUnit v2 has no dynamic skip without an extra package
            // (SkipException only takes effect in v3), so without the file
            // the test passes without doing anything.
            output.WriteLine("OMITIDO: define ASOCIA_REAL_STATEMENT con la ruta del extracto para ejecutar este test.");
            return;
        }

        using var stream = File.OpenRead(path);
        var parser = new CaixaBankXlsParser();
        Assert.True(parser.CanParse(Path.GetFileName(path), stream));

        var parsed = parser.Parse(stream);
        Assert.NotEmpty(parsed.Transactions);

        var credits = parsed.Transactions.Count(t => t.Amount > 0);
        var debits = parsed.Transactions.Count(t => t.Amount < 0);
        var first = parsed.Transactions.Min(t => t.BookingDate);
        var last = parsed.Transactions.Max(t => t.BookingDate);
        var incoherent = BankStatementRules.FirstIncoherentRow(parsed.Transactions);

        output.WriteLine($"filas={parsed.Transactions.Count} ingresos={credits} gastos={debits}");
        output.WriteLine($"desde={first:yyyy-MM-dd} hasta={last:yyyy-MM-dd}");
        output.WriteLine($"iban={(parsed.AccountIban is null ? "no" : "si")} primera_incoherente={(incoherent?.ToString() ?? "ninguna")}");
    }
}
