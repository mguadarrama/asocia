using System.Text;
using Asocia.Core.Banking;

namespace Asocia.Tests.Banking.UseCases;

// BankStatementImporter de Core con repositorios falsos.
// BankStatementImporterTests y CaixaEnginyersImportTests lo prueban contra
// SQLite con los extractos inventados.
public sealed class BankStatementImporterUseCaseTests
{
    private const string Iban = "ES00 0000 0000 0000 0000 1234";
    private const string NormalizedIban = "ES0000000000000000001234";

    private readonly BankingWorld _world = new();

    [Fact]
    public async Task Import_CreatesAccountByIban_AndSavesNewMovementsAsUnreviewed_InOneTransaction()
    {
        var parser = Parser("A", Iban, Row(1, 3, 60m, 160m), Row(2, 2, 40m, 100m));

        var result = await _world.Importer(parser).ImportAsync(File("A"), "moviments.xls", null, 7);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        var account = Assert.Single(_world.Accounts.Accounts);
        Assert.Equal(NormalizedIban, account.Iban);
        Assert.Equal("1234", account.DisplayName);
        Assert.Equal("A", account.ParserKey);
        Assert.Same(account, result.Account);

        var import = Assert.Single(_world.Imports.Imports);
        Assert.Equal(7, import.ImportedByMemberId);
        Assert.Equal(2, import.TotalRows);
        Assert.Equal(2, import.NewRows);
        Assert.Equal(0, import.DuplicateRows);
        Assert.Equal(new DateOnly(2027, 3, 2), import.FirstBookingDate);
        Assert.Equal(new DateOnly(2027, 3, 3), import.LastBookingDate);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, import.ImportedAtUtc);

        Assert.Equal(2, _world.Movements.Transactions.Count);
        Assert.All(_world.Movements.Transactions, t =>
        {
            Assert.Equal(BankTransactionStatus.Unreviewed, t.Status);
            Assert.Equal(import.Id, t.ImportId);
            Assert.Equal(account.Id, t.BankAccountId);
            Assert.Equal(64, t.Fingerprint.Length);
        });
        Assert.Equal(1, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.Null(result.BalanceWarningRow);
    }

    [Fact]
    public async Task Import_OverlappingStatement_OnlyAddsTheNewMovements()
    {
        var first = Parser("A", Iban, Row(1, 3, 60m, 160m), Row(2, 2, 40m, 100m));
        await _world.Importer(first).ImportAsync(File("A primer"), "gener.xls", null, null);

        // El segundo extracto repite los dos movimientos y trae uno nuevo.
        var second = Parser(
            "A", Iban, Row(1, 4, 10m, 170m), Row(2, 3, 60m, 160m), Row(3, 2, 40m, 100m));
        var result = await _world.Importer(second).ImportAsync(File("A segon"), "febrer.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(1, result.NewRows);
        Assert.Equal(2, result.DuplicateRows);
        Assert.Equal(3, _world.Movements.Transactions.Count);
        Assert.Single(_world.Accounts.Accounts);
    }

    [Fact]
    public async Task Import_SameFileAndRangeTwice_IsAlreadyImported_AndDoesNotCommit()
    {
        var parser = Parser("A", Iban, Row(1, 3, 60m, 160m));
        var importer = _world.Importer(parser);
        await importer.ImportAsync(File("A"), "moviments.xls", null, null);

        var again = await importer.ImportAsync(File("A"), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.AlreadyImported, again.Outcome);
        Assert.Equal(1, again.NewRows);
        Assert.NotNull(again.Account);
        Assert.Single(_world.Imports.Imports);
        Assert.Single(_world.Movements.Transactions);
        Assert.Equal(2, _world.UnitOfWork.TransactionsBegun);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);
        Assert.False(_world.UnitOfWork.InTransaction);
    }

    [Fact]
    public async Task Import_SameFileWithAnotherRange_AddsTheSkippedMovements()
    {
        var parser = Parser("A", Iban, Row(1, 20, 60m, 160m), Row(2, 5, 40m, 100m));
        var importer = _world.Importer(parser);
        var partial = await importer.ImportAsync(
            File("A"), "moviments.xls", null, null, fromDate: new DateOnly(2027, 3, 10));
        Assert.Equal(1, partial.NewRows);
        Assert.Equal(1, partial.SkippedBeforeDate);

        var full = await importer.ImportAsync(File("A"), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, full.Outcome);
        Assert.Equal(1, full.NewRows);
        Assert.Equal(1, full.DuplicateRows);
        Assert.Equal(2, _world.Imports.Imports.Count);
    }

    [Fact]
    public async Task Import_PicksTheParserThatRecognizesTheContent()
    {
        _world.Accounts.AddAccount(1, NormalizedIban);
        var first = Parser("A", Iban, Row(1, 3, 60m, 160m));
        var second = Parser("B", Iban, Row(1, 3, 25m, 125m), Row(2, 2, 25m, 100m));

        var result = await _world.Importer(first, second).ImportAsync(File("B"), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(2, result.NewRows);
        Assert.All(_world.Movements.Transactions, t => Assert.Equal(25m, t.Amount));
    }

    [Fact]
    public async Task Import_UnrecognizedFile_IsFormatError_WithoutTransaction()
    {
        var result = await _world.Importer(Parser("A", Iban)).ImportAsync(File("Z"), "res.txt", null, null);

        Assert.Equal(BankStatementImportOutcome.FormatError, result.Outcome);
        Assert.Equal(BankStatementErrorCode.NotRecognized, result.ErrorCode);
        Assert.Equal(0, _world.UnitOfWork.TransactionsBegun);
    }

    [Fact]
    public async Task Import_ParserFails_IsFormatErrorWithCodeAndRow()
    {
        var parser = Parser("A", Iban);
        parser.FailWith = new BankStatementFormatException(BankStatementErrorCode.Other, "fila dolenta", 9);

        var result = await _world.Importer(parser).ImportAsync(File("A"), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.FormatError, result.Outcome);
        Assert.Equal(BankStatementErrorCode.Other, result.ErrorCode);
        Assert.Equal(9, result.ErrorRow);
        Assert.Equal(0, _world.UnitOfWork.TransactionsBegun);
    }

    [Fact]
    public async Task Import_WithoutIban_UsesTheSelectedAccount_OrAsksForOne()
    {
        var account = _world.Accounts.AddAccount(1, NormalizedIban);
        var parser = Parser("A", null, Row(1, 3, 60m, 160m));

        var missing = await _world.Importer(parser).ImportAsync(File("A"), "banc.csv", null, null);
        Assert.Equal(BankStatementImportOutcome.AccountRequired, missing.Outcome);
        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
        Assert.Empty(_world.Movements.Transactions);

        var chosen = await _world.Importer(parser).ImportAsync(File("A"), "banc.csv", account.Id, null);
        Assert.Equal(BankStatementImportOutcome.Imported, chosen.Outcome);
        Assert.Same(account, chosen.Account);
        Assert.Single(_world.Movements.Transactions);
    }

    [Fact]
    public async Task Import_InvalidRange_DoesNothing()
    {
        var result = await _world.Importer(Parser("A", Iban, Row(1, 3, 60m, 160m))).ImportAsync(
            File("A"), "moviments.xls", null, null,
            fromDate: new DateOnly(2027, 3, 5), toDate: new DateOnly(2027, 3, 1));

        Assert.Equal(BankStatementImportOutcome.InvalidDateRange, result.Outcome);
        Assert.Empty(_world.Movements.Transactions);
        Assert.Equal(0, _world.UnitOfWork.TransactionsBegun);
    }

    [Fact]
    public async Task Import_IncoherentBalances_StillImports_WithWarningRow()
    {
        var parser = Parser("A", Iban, Row(4, 3, 60m, 999m), Row(5, 2, 60m, 160m), Row(6, 1, 60m, 100m));

        var result = await _world.Importer(parser).ImportAsync(File("A"), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(4, result.BalanceWarningRow);
        Assert.Equal(3, _world.Movements.Transactions.Count);
    }

    [Fact]
    public async Task ListImports_IsForwardedToTheReadPort()
    {
        _ = await _world.Importer().ListImportsAsync();

        Assert.Equal(1, _world.ImportQueries.Calls);
    }

    [Fact]
    public void Fingerprints_CountRepeatedMovementsInFileOrder()
    {
        var rows = new[] { Row(1, 3, 60m, null), Row(2, 3, 60m, null) };

        var fingerprints = BankStatementRules.ComputeFingerprints(Iban, rows);

        Assert.NotEqual(fingerprints[0].Fingerprint, fingerprints[1].Fingerprint);
        Assert.Equal(
            TransactionFingerprint.Compute(Iban, rows[1].BookingDate, rows[1].ValueDate, 60m, null, "TRASPAS", "QUOTA", 1),
            fingerprints[1].Fingerprint);
    }

    private static ParsedTransaction Row(int row, int day, decimal amount, decimal? balance) =>
        new(row, new DateOnly(2027, 3, day), new DateOnly(2027, 3, day), "TRASPAS", "QUOTA", amount, balance);

    private static FakeStatementParser Parser(string marker, string? iban, params ParsedTransaction[] rows) =>
        new(marker, marker, new ParsedStatement(iban, rows));

    private static MemoryStream File(string content) => new(Encoding.UTF8.GetBytes(content));
}
