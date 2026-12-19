using Asocia.Core.Banking;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Import;

// Tests del servicio de importacion sobre la base de datos real (SQLite).
// Los .xls son inventados y viven en tests/Asocia.Tests/Fixtures/Banking/:
// caixabank-sample.xls (15 movimientos) y caixabank-sample-overlap.xls
// (sus 7 filas mas recientes son identicas a las del primero y trae 8 nuevas).
public sealed class BankStatementImporterTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task ImportSample_CreatesAccountAndFifteenTransactions()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var result = await importer.ImportAsync(SampleStream(), "moviments.xls", null, importedByMemberId: null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(15, result.NewRows);
        Assert.Equal(0, result.DuplicateRows);
        Assert.Null(result.BalanceWarningRow);
        Assert.NotNull(result.Account);
        Assert.Equal("ES0000000000000000000000", result.Account.Iban);
        Assert.Equal("0000", result.Account.DisplayName);
        Assert.NotNull(result.Import);
        Assert.Equal(15, result.Import.TotalRows);
        Assert.Equal(new DateOnly(2027, 1, 10), result.Import.FirstBookingDate);
        Assert.Equal(new DateOnly(2027, 2, 28), result.Import.LastBookingDate);

        Assert.Equal(15, await db.BankTransactions.CountAsync());
        Assert.True(await db.BankTransactions.AllAsync(t => t.Status == BankTransactionStatus.Unreviewed));
    }

    [Fact]
    public async Task ImportSameFileTwice_SecondIsAlreadyImported()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);
        var treasurerId = await AddMemberAsync(scope.ServiceProvider, AppRole.Treasurer);

        var first = await importer.ImportAsync(SampleStream(), "moviments.xls", null, treasurerId);
        var second = await importer.ImportAsync(SampleStream(), "moviments.xls", null, treasurerId);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.AlreadyImported, second.Outcome);
        Assert.Equal(first.Import!.Id, second.Import!.Id);
        Assert.Equal(15, await db.BankTransactions.CountAsync());
        Assert.Equal(1, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task ImportOverlappingExtract_CreatesOnlyNewOnes()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var first = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);
        var second = await importer.ImportAsync(OverlapStream(), "moviments-2.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.Imported, second.Outcome);
        Assert.Equal(8, second.NewRows);
        Assert.Equal(7, second.DuplicateRows);
        Assert.Equal(first.Account!.Id, second.Account!.Id);
        Assert.Equal(23, await db.BankTransactions.CountAsync());
    }

    [Fact]
    public async Task RowsDifferingOnlyInBalance_AreTwoMovements()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);

        var twins = await db.BankTransactions
            .Where(t => t.Movement == "TRANSF AL SEU FAVOR" && t.Details == "QUOTA 2027 SOCI 112")
            .OrderBy(t => t.Balance)
            .ToListAsync();

        Assert.Equal(2, twins.Count);
        Assert.NotEqual(twins[0].Fingerprint, twins[1].Fingerprint);
        Assert.Equal(1190.70m, twins[0].Balance);
        Assert.Equal(1250.70m, twins[1].Balance);
    }

    [Fact]
    public async Task NonStatementFile_ReturnsNotRecognized_AndCreatesNothing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        using var content = new MemoryStream("hello, this is not a statement"u8.ToArray());
        var result = await importer.ImportAsync(content, "notas.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.FormatError, result.Outcome);
        Assert.Equal(BankStatementErrorCode.NotRecognized, result.ErrorCode);
        Assert.Equal(0, await db.BankAccounts.CountAsync());
        Assert.Equal(0, await db.BankTransactions.CountAsync());
        Assert.Equal(0, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task FailureMidImport_RollsBackEverything()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importer = ManualImporter(scope, new NullMovementParser());

        using var content = new MemoryStream("fake"u8.ToArray());
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => importer.ImportAsync(content, "moviments.xls", null, null));

        using var check = factory.Services.CreateScope();
        var fresh = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(0, await fresh.BankAccounts.CountAsync());
        Assert.Equal(0, await fresh.BankTransactions.CountAsync());
        Assert.Equal(0, await fresh.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task FileWithoutIban_UsesSelectedAccount()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var accountId = await AddAccountAsync(scope.ServiceProvider);
        var importer = ManualImporter(scope, new NoIbanParser());

        using var content = new MemoryStream("fake"u8.ToArray());
        var result = await importer.ImportAsync(content, "banc.csv", accountId, null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(accountId, result.Account!.Id);
        Assert.Equal(2, result.NewRows);
    }

    [Fact]
    public async Task FileWithoutIbanAndNoAccountSelected_ReturnsAccountRequired()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importer = ManualImporter(scope, new NoIbanParser());

        using var content = new MemoryStream("fake"u8.ToArray());
        var result = await importer.ImportAsync(content, "banc.csv", null, null);

        Assert.Equal(BankStatementImportOutcome.AccountRequired, result.Outcome);
        Assert.Equal(0, await db.BankTransactions.CountAsync());
        Assert.Equal(0, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task IncoherentBalances_StillImports_WithWarningRow()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importer = ManualImporter(scope, new IncoherentParser());

        using var content = new MemoryStream("fake"u8.ToArray());
        var result = await importer.ImportAsync(content, "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(3, result.NewRows);
        Assert.Equal(4, result.BalanceWarningRow);
        Assert.Equal(3, await db.BankTransactions.CountAsync());
    }

    [Fact]
    public async Task ImportWithFromDate_OnlyImportsMovementsSinceThatDate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var result = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: new DateOnly(2027, 2, 1));

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(10, result.NewRows);
        Assert.Equal(0, result.DuplicateRows);
        Assert.Equal(5, result.SkippedBeforeDate);
        Assert.NotNull(result.Import);
        Assert.Equal(15, result.Import.TotalRows);
        Assert.Equal(10, result.Import.NewRows);
        Assert.Equal(0, result.Import.DuplicateRows);
        Assert.Equal(5, result.Import.SkippedBeforeDate);
        Assert.Equal(new DateOnly(2027, 2, 2), result.Import.FirstBookingDate);
        Assert.Equal(new DateOnly(2027, 2, 28), result.Import.LastBookingDate);

        Assert.Equal(10, await db.BankTransactions.CountAsync());
        Assert.True(await db.BankTransactions.AllAsync(t => t.BookingDate >= new DateOnly(2027, 2, 1)));
    }

    [Fact]
    public async Task ReimportWithSameFromDate_IsAlreadyImported()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);
        var fromDate = new DateOnly(2027, 2, 1);

        var first = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: fromDate);
        var second = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: fromDate);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.AlreadyImported, second.Outcome);
        Assert.Equal(first.Import!.Id, second.Import!.Id);
        Assert.Equal(10, await db.BankTransactions.CountAsync());
        Assert.Equal(1, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task ImportWithDateThenWithout_AddsOnlyEarlierMovements()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var first = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: new DateOnly(2027, 2, 1));
        var second = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.Imported, second.Outcome);
        Assert.Equal(10, first.NewRows);
        Assert.Equal(5, second.NewRows);
        Assert.Equal(10, second.DuplicateRows);
        Assert.Equal(0, second.SkippedBeforeDate);
        Assert.Equal(15, await db.BankTransactions.CountAsync());
        Assert.Equal(2, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task ImportWithToDate_OnlyImportsMovementsUntilThatDate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var result = await importer.ImportAsync(
            SampleStream(), "moviments.xls", null, null, toDate: new DateOnly(2027, 2, 15));

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(10, result.NewRows);
        Assert.Equal(0, result.DuplicateRows);
        Assert.Equal(0, result.SkippedBeforeDate);
        Assert.Equal(5, result.SkippedAfterDate);
        Assert.NotNull(result.Import);
        Assert.Equal(15, result.Import.TotalRows);
        Assert.Equal(10, result.Import.NewRows);
        Assert.Equal(0, result.Import.DuplicateRows);
        Assert.Equal(0, result.Import.SkippedBeforeDate);
        Assert.Equal(5, result.Import.SkippedAfterDate);
        Assert.Equal(new DateOnly(2027, 1, 10), result.Import.FirstBookingDate);
        Assert.Equal(new DateOnly(2027, 2, 15), result.Import.LastBookingDate);

        Assert.Equal(10, await db.BankTransactions.CountAsync());
        Assert.True(await db.BankTransactions.AllAsync(t => t.BookingDate <= new DateOnly(2027, 2, 15)));
    }

    [Fact]
    public async Task ImportWithFromAndToDate_ImportsOnlyThatRange()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var result = await importer.ImportAsync(
            SampleStream(),
            "moviments.xls",
            null,
            null,
            fromDate: new DateOnly(2027, 2, 1),
            toDate: new DateOnly(2027, 2, 15));

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(5, result.NewRows);
        Assert.Equal(0, result.DuplicateRows);
        Assert.Equal(5, result.SkippedBeforeDate);
        Assert.Equal(5, result.SkippedAfterDate);
        Assert.Equal(5, result.Import!.SkippedBeforeDate);
        Assert.Equal(5, result.Import.SkippedAfterDate);
        Assert.Equal(new DateOnly(2027, 2, 2), result.Import.FirstBookingDate);
        Assert.Equal(new DateOnly(2027, 2, 15), result.Import.LastBookingDate);

        Assert.Equal(5, await db.BankTransactions.CountAsync());
        Assert.True(await db.BankTransactions.AllAsync(t =>
            t.BookingDate >= new DateOnly(2027, 2, 1) && t.BookingDate <= new DateOnly(2027, 2, 15)));
    }

    [Fact]
    public async Task ImportWithFromAfterTo_ReturnsInvalidDateRange_AndImportsNothing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var result = await importer.ImportAsync(
            SampleStream(),
            "moviments.xls",
            null,
            null,
            fromDate: new DateOnly(2027, 2, 20),
            toDate: new DateOnly(2027, 2, 1));

        Assert.Equal(BankStatementImportOutcome.InvalidDateRange, result.Outcome);
        Assert.Equal(0, await db.BankAccounts.CountAsync());
        Assert.Equal(0, await db.BankTransactions.CountAsync());
        Assert.Equal(0, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task ImportTwoRangesOfSameFile_AddsMovementsOfSecondRange()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var january = await importer.ImportAsync(
            SampleStream(),
            "moviments.xls",
            null,
            null,
            fromDate: new DateOnly(2027, 1, 1),
            toDate: new DateOnly(2027, 1, 31));
        var february = await importer.ImportAsync(
            SampleStream(),
            "moviments.xls",
            null,
            null,
            fromDate: new DateOnly(2027, 2, 1),
            toDate: new DateOnly(2027, 2, 28));

        Assert.Equal(BankStatementImportOutcome.Imported, january.Outcome);
        Assert.Equal(5, january.NewRows);
        Assert.Equal(10, january.SkippedAfterDate);
        Assert.Equal(BankStatementImportOutcome.Imported, february.Outcome);
        Assert.Equal(10, february.NewRows);
        Assert.Equal(5, february.SkippedBeforeDate);
        Assert.Equal(0, february.SkippedAfterDate);
        Assert.Equal(15, await db.BankTransactions.CountAsync());
        Assert.Equal(2, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task ImportTwoRangesThenWholeFile_AddsOnlyWhatWasMissing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        await importer.ImportAsync(
            SampleStream(), "moviments.xls", null, null,
            fromDate: new DateOnly(2027, 1, 1), toDate: new DateOnly(2027, 1, 31));
        await importer.ImportAsync(
            SampleStream(), "moviments.xls", null, null,
            fromDate: new DateOnly(2027, 2, 1), toDate: new DateOnly(2027, 2, 15));

        var whole = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, whole.Outcome);
        Assert.Equal(5, whole.NewRows);
        Assert.Equal(10, whole.DuplicateRows);
        Assert.Equal(0, whole.SkippedBeforeDate);
        Assert.Equal(0, whole.SkippedAfterDate);
        Assert.Equal(15, await db.BankTransactions.CountAsync());
        Assert.Equal(3, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task ReimportSameRange_IsAlreadyImported()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);
        var fromDate = new DateOnly(2027, 2, 1);
        var toDate = new DateOnly(2027, 2, 15);

        var first = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: fromDate, toDate: toDate);
        var second = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: fromDate, toDate: toDate);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.AlreadyImported, second.Outcome);
        Assert.Equal(first.Import!.Id, second.Import!.Id);
        Assert.Equal(5, second.SkippedBeforeDate);
        Assert.Equal(5, second.SkippedAfterDate);
        Assert.Equal(5, await db.BankTransactions.CountAsync());
        Assert.Equal(1, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task SameFileDifferentRange_WithNothingNew_IsNotReportedAsAlreadyImported()
    {
        // El SHA256 identifica el fichero, pero no el rango: tras importar
        // todo el fichero se puede registrar otro rango sin que la app lo
        // confunda con la importacion anterior.
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);
        var range = await importer.ImportAsync(
            SampleStream(), "moviments.xls", null, null,
            fromDate: new DateOnly(2027, 2, 1), toDate: new DateOnly(2027, 2, 15));

        Assert.Equal(BankStatementImportOutcome.Imported, range.Outcome);
        Assert.Equal(0, range.NewRows);
        Assert.Equal(5, range.DuplicateRows);
        Assert.Equal(5, range.SkippedBeforeDate);
        Assert.Equal(5, range.SkippedAfterDate);
        Assert.Equal(15, await db.BankTransactions.CountAsync());
        Assert.Equal(2, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task Fingerprints_AreStable_WhenFilteringByToDate()
    {
        // La huella se calcula sobre todo el fichero antes de filtrar: al
        // limitar por la fecha final, las huellas de los importados son las
        // mismas que las de la importacion completa.
        List<string> full;
        using (var factory = new AsociaWebFactory(_data.Path))
        {
            factory.CreateClient().Dispose();
            using var scope = factory.Services.CreateScope();
            var (db, importer) = Resolve(scope);
            await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);
            full = await db.BankTransactions.OrderBy(t => t.Fingerprint).Select(t => t.Fingerprint).ToListAsync();
            Assert.Equal(15, full.Count);
        }

        using var data2 = new TempDataPath();
        List<string> filtered;
        using (var factory = new AsociaWebFactory(data2.Path))
        {
            factory.CreateClient().Dispose();
            using var scope = factory.Services.CreateScope();
            var (db, importer) = Resolve(scope);
            var result = await importer.ImportAsync(
                SampleStream(), "moviments.xls", null, null, toDate: new DateOnly(2027, 2, 15));
            Assert.Equal(5, result.SkippedAfterDate);
            filtered = await db.BankTransactions.OrderBy(t => t.Fingerprint).Select(t => t.Fingerprint).ToListAsync();
            Assert.Equal(10, filtered.Count);
        }

        Assert.All(filtered, f => Assert.Contains(f, full));
    }

    [Fact]
    public async Task Fingerprints_AreStable_WhenFilteringByDate()
    {
        // Las huellas de los movimientos importados no cambian por haber
        // filtrado dias anteriores: el contador "n" se calcula sobre todo
        // el fichero antes de filtrar.
        List<string> full;
        using (var factory = new AsociaWebFactory(_data.Path))
        {
            factory.CreateClient().Dispose();
            using var scope = factory.Services.CreateScope();
            var (db, importer) = Resolve(scope);
            await importer.ImportAsync(SampleStream(), "moviments.xls", null, null);
            full = await db.BankTransactions.OrderBy(t => t.Fingerprint).Select(t => t.Fingerprint).ToListAsync();
            Assert.Equal(15, full.Count);
        }

        using var data2 = new TempDataPath();
        List<string> filtered;
        using (var factory = new AsociaWebFactory(data2.Path))
        {
            factory.CreateClient().Dispose();
            using var scope = factory.Services.CreateScope();
            var (db, importer) = Resolve(scope);
            var result = await importer.ImportAsync(SampleStream(), "moviments.xls", null, null, fromDate: new DateOnly(2027, 2, 1));
            Assert.Equal(5, result.SkippedBeforeDate);
            filtered = await db.BankTransactions.OrderBy(t => t.Fingerprint).Select(t => t.Fingerprint).ToListAsync();
            Assert.Equal(10, filtered.Count);
        }

        Assert.Equal(10, filtered.Count);
        Assert.All(filtered, f => Assert.Contains(f, full));
    }

    // El importador con un parser de prueba y el resto de piezas del
    // contenedor (repositorios, IUnitOfWork y reloj del scope).
    private static IBankStatementImporter ManualImporter(IServiceScope scope, IBankStatementParser parser) =>
        ActivatorUtilities.CreateInstance<BankStatementImporter>(
            scope.ServiceProvider, (IEnumerable<IBankStatementParser>)new[] { parser });

    private static (AsociaDbContext Db, IBankStatementImporter Importer) Resolve(IServiceScope scope)
    {
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importer = scope.ServiceProvider.GetRequiredService<IBankStatementImporter>();
        return (db, importer);
    }

    private static MemoryStream SampleStream() => new(File.ReadAllBytes(FixturePath("caixabank-sample.xls")), writable: false);

    private static MemoryStream OverlapStream() => new(File.ReadAllBytes(FixturePath("caixabank-sample-overlap.xls")), writable: false);

    private static string FixturePath(string name)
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

        return Path.Combine(dir.FullName, "tests", "Asocia.Tests", "Fixtures", "Banking", name);
    }

    private static async Task<int> AddMemberAsync(IServiceProvider services, AppRole? role = null)
    {
        using var memberScope = services.CreateScope();
        var db = memberScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();

        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member.Id;
    }

    private static async Task<int> AddAccountAsync(IServiceProvider services)
    {
        using var accountScope = services.CreateScope();
        var db = accountScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = TestData.BankAccount(displayName: "Principal");
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    // Falla a mitad de la importacion: el segundo movimiento trae un
    // Movement nulo y la huella no se puede calcular. La cuenta ya se ha
    // creado dentro de la transaccion, asi que este test demuestra que el
    // rollback tambien deshace la cuenta.
    private sealed class NullMovementParser : IBankStatementParser
    {
        public string Key => "test-null";

        public string DisplayName => "Test";

        public bool CanParse(string fileName, Stream content) => true;

        public ParsedStatement Parse(Stream content) => new(
            "ES0000000000000000000000",
            [
                new ParsedTransaction(4, new DateOnly(2027, 2, 20), new DateOnly(2027, 2, 20), "TRASPAS", "QUOTA", 60m, 100m),
                new ParsedTransaction(5, new DateOnly(2027, 2, 19), new DateOnly(2027, 2, 19), null!, "QUOTA", 60m, 40m),
            ]);
    }

    private sealed class NoIbanParser : IBankStatementParser
    {
        public string Key => "test-noiban";

        public string DisplayName => "Test";

        public bool CanParse(string fileName, Stream content) => true;

        public ParsedStatement Parse(Stream content) => new(
            null,
            [
                new ParsedTransaction(2, new DateOnly(2027, 2, 20), new DateOnly(2027, 2, 20), "TRASPAS", "QUOTA 1", 60m, 120m),
                new ParsedTransaction(3, new DateOnly(2027, 2, 19), new DateOnly(2027, 2, 19), "TRASPAS", "QUOTA 2", 60m, 60m),
            ]);
    }

    private sealed class IncoherentParser : IBankStatementParser
    {
        public string Key => "test-incoherent";

        public string DisplayName => "Test";

        public bool CanParse(string fileName, Stream content) => true;

        public ParsedStatement Parse(Stream content) => new(
            "ES0000000000000000000000",
            [
                new ParsedTransaction(4, new DateOnly(2027, 2, 20), new DateOnly(2027, 2, 20), "TRASPAS", "QUOTA 1", 60m, 999m),
                new ParsedTransaction(5, new DateOnly(2027, 2, 19), new DateOnly(2027, 2, 19), "TRASPAS", "QUOTA 2", 60m, 160m),
                new ParsedTransaction(6, new DateOnly(2027, 2, 18), new DateOnly(2027, 2, 18), "TRASPAS", "QUOTA 3", 60m, 100m),
            ]);
    }
}
