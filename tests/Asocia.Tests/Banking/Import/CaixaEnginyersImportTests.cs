using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Banking.Reconciliation;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking.Parsers;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Import;

// Importación y emparejamiento del extracto de Caixa d'Enginyers. El
// fichero se genera en el test con datos inventados y el mismo formato
// (HTML windows-1252, orden del más antiguo al más reciente).
public sealed class CaixaEnginyersImportTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static readonly (DateOnly, DateOnly, string, decimal)[] TwoMovements =
    [
        (new DateOnly(2027, 1, 5), new DateOnly(2027, 1, 5), "TRANSF CTE DE: NÚRIA SERRA MAS", 60m),
        (new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 1), "COMISSIÓ MANTENIMENT: QUOTA", -10m),
    ];

    private static MemoryStream TwoMovementStream() =>
        new(CaixaEnginyersSample.Build(1000m, TwoMovements), writable: false);

    [Fact]
    public async Task Import_CreatesTheAccount_WithoutBalanceWarning()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var result = await importer.ImportAsync(TwoMovementStream(), "extracte.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, result.Outcome);
        Assert.Equal(2, result.NewRows);
        Assert.Equal(0, result.DuplicateRows);
        Assert.Null(result.BalanceWarningRow);
        Assert.Equal(CaixaEnginyersSample.Iban, result.Account!.Iban);
        Assert.Equal("caixa-enginyers", result.Account.ParserKey);
        Assert.Equal(2, await db.BankTransactions.CountAsync());
    }

    [Fact]
    public async Task ImportSameFileTwice_SecondIsAlreadyImported()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var first = await importer.ImportAsync(TwoMovementStream(), "extracte.xls", null, null);
        var second = await importer.ImportAsync(TwoMovementStream(), "extracte.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.AlreadyImported, second.Outcome);
        Assert.Equal(first.Import!.Id, second.Import!.Id);
        Assert.Equal(2, await db.BankTransactions.CountAsync());
        Assert.Equal(1, await db.BankStatementImports.CountAsync());
        Assert.Equal(0, await db.BankAccounts.CountAsync(a => a.ParserKey != "caixa-enginyers"));
    }

    [Fact]
    public async Task OverlappingStatement_CreatesOnlyTheNewMovements()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient().Dispose();
        using var scope = factory.Services.CreateScope();
        var (db, importer) = Resolve(scope);

        var first = await importer.ImportAsync(TwoMovementStream(), "gener.xls", null, null);
        var overlapping = new MemoryStream(
            CaixaEnginyersSample.Build(
                1000m,
                [
                    .. TwoMovements,
                    (new DateOnly(2027, 2, 15), new DateOnly(2027, 2, 15), "TRASPAS A: OBRES MUNICIPALS", -75m),
                ]),
            writable: false);

        var second = await importer.ImportAsync(overlapping, "febrer.xls", null, null);

        Assert.Equal(BankStatementImportOutcome.Imported, first.Outcome);
        Assert.Equal(BankStatementImportOutcome.Imported, second.Outcome);
        Assert.Equal(1, second.NewRows);
        Assert.Equal(2, second.DuplicateRows);
        Assert.Equal(first.Account!.Id, second.Account!.Id);
        Assert.Equal(3, await db.BankTransactions.CountAsync());
    }

    [Fact]
    public async Task IncomeFromMember_IsSuggestedForThatMember()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services,
            email: "nuria@example.org",
            number: 7,
            firstName: "Núria",
            lastName: "Serra Mas");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        using (var chargeScope = factory.Services.CreateScope())
        {
            await chargeScope.ServiceProvider.GetRequiredService<IFeeChargeService>().CreateSingleAsync(
                memberId, feeTypeId, 60m, new DateOnly(2027, 3, 31), "Cuota anual 2027");
        }

        using (var importScope = factory.Services.CreateScope())
        {
            var importer = importScope.ServiceProvider.GetRequiredService<IBankStatementImporter>();
            await importer.ImportAsync(TwoMovementStream(), "extracte.xls", null, null);
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var transaction = await db.BankTransactions.SingleAsync(t => t.Amount > 0);
        Assert.Equal("TRANSF CTE DE", transaction.Movement);
        Assert.Equal("NÚRIA SERRA MAS", transaction.Details);

        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var candidates = await ReconciliationCandidates.LoadAsync(db, today);
        var best = scope.ServiceProvider.GetRequiredService<IPaymentMatcher>()
            .Suggest(transaction, candidates)
            .FirstOrDefault();

        Assert.NotNull(best);
        Assert.Equal(memberId, best.MemberId);
        Assert.Contains(MatchReason.NameMatch, best.Reasons);
    }

    private static (AsociaDbContext Db, IBankStatementImporter Importer) Resolve(IServiceScope scope)
    {
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var importer = scope.ServiceProvider.GetRequiredService<IBankStatementImporter>();
        return (db, importer);
    }
}
