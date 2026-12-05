using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Exportacion contable para la gestoria (tarea 255): movimientos del banco y
// de la caja con su socio, su NIF y su cuota, sin clasificar marcados y el
// resumen por categoria. SQLite real y datos inventados.
[Collection("LedgerTests")]
public sealed class LedgerExportServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Build_ReturnsBankAndCashMovementsWithAccountConceptAndSign()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var insurance = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Seguros", kind: LedgerCategoryKind.Expense);
        var material = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Material", kind: LedgerCategoryKind.Expense, sortOrder: 20);

        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            amount: -50m,
            status: BankTransactionStatus.Categorized,
            movement: "REBUT",
            details: "ASSEGURANCA LOCAL",
            categoryId: insurance,
            bookingDate: new DateOnly(2027, 2, 10));
        var cash = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja principal", openingBalance: 0);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cash, new DateOnly(2027, 2, 15), "Compra de material", -20.5m,
            categoryId: material);

        var result = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(new DateOnly(2027, 2, 1), result.From);
        Assert.Equal(new DateOnly(2027, 2, 28), result.To);
        Assert.Equal(2, result.Movements.Count);

        var bank = Assert.Single(
            result.Movements, movement => movement.AccountKind == LedgerExportAccountKind.Bank);
        Assert.Equal(new DateOnly(2027, 2, 10), bank.Date);
        Assert.Equal("Cuenta principal", bank.AccountName);
        Assert.Equal("REBUT - ASSEGURANCA LOCAL", bank.Concept);
        Assert.Equal(-50m, bank.Amount);
        Assert.Equal(LedgerExportDirection.Expense, bank.Direction);
        Assert.Equal("Seguros", bank.CategoryName);
        Assert.True(bank.IsClassified);
        Assert.Null(bank.MemberNumber);
        Assert.Null(bank.FeePaymentReference);

        var cashRow = Assert.Single(
            result.Movements, movement => movement.AccountKind == LedgerExportAccountKind.Cash);
        Assert.Equal("Caja principal", cashRow.AccountName);
        Assert.Equal("Compra de material", cashRow.Concept);
        Assert.Equal(-20.5m, cashRow.Amount);
        Assert.Equal("Material", cashRow.CategoryName);
        Assert.True(cashRow.IsClassified);
    }

    [Fact]
    public async Task Build_MarksUnclassifiedMovementsAndKeepsTransferApart()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var electricity = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Luz", kind: LedgerCategoryKind.Expense);
        var transfer = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso", kind: LedgerCategoryKind.Transfer, sortOrder: 20);

        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            amount: 10m,
            movement: "INGRES",
            details: "DONATIU",
            bookingDate: new DateOnly(2027, 2, 5));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            amount: -5m,
            status: BankTransactionStatus.Categorized,
            movement: "REBUT",
            details: "ELECTRICITAT",
            categoryId: electricity,
            bookingDate: new DateOnly(2027, 2, 8));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            amount: -15m,
            status: BankTransactionStatus.Categorized,
            movement: "REINTEGRAMENT",
            details: "CAPSA FORT",
            categoryId: transfer,
            bookingDate: new DateOnly(2027, 2, 9));
        var cash = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja", openingBalance: 0);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cash, new DateOnly(2027, 2, 12), "Venta de camisetas", 20m);

        var result = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        var unclassifiedBank = Assert.Single(
            result.Movements, movement => movement.Concept == "INGRES - DONATIU");
        Assert.False(unclassifiedBank.IsClassified);
        Assert.Null(unclassifiedBank.CategoryName);

        var unclassifiedCash = Assert.Single(
            result.Movements, movement => movement.Concept == "Venta de camisetas");
        Assert.False(unclassifiedCash.IsClassified);

        var traslado = Assert.Single(
            result.Movements, movement => movement.CategoryName == "Traspaso");
        Assert.True(traslado.IsTransfer);

        // Sin clasificar: 10 del banco + 20 de la caja, los dos ingresos.
        var unclassifiedIncome = Assert.Single(
            result.Summary,
            line => line.CategoryKind == LedgerExportCategoryKind.Unclassified
                && line.Kind == LedgerExportSummaryKind.Income);
        Assert.Equal(30m, unclassifiedIncome.Amount);

        var electricityTotal = Assert.Single(
            result.Summary, line => line.CategoryName == "Luz");
        Assert.Equal(LedgerExportSummaryKind.Expense, electricityTotal.Kind);
        Assert.Equal(5m, electricityTotal.Amount);

        var transferTotal = Assert.Single(
            result.Summary, line => line.CategoryName == "Traspaso");
        Assert.Equal(LedgerExportSummaryKind.Transfer, transferTotal.Kind);
        Assert.Equal(-15m, transferTotal.Amount);
    }

    [Fact]
    public async Task Build_FeePaymentsCarryMemberNumberNameNifAndReference()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia.cuota@example.org", number: 42);
        await SetNationalIdAsync(factory.Services, memberId, "00000000T");

        var bankMovementId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            amount: 30m,
            status: BankTransactionStatus.Matched,
            movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER",
            bookingDate: new DateOnly(2027, 2, 20));
        var bankPaymentId = await AccountStatementTestHelper.SeedFeePaymentAsync(
            factory.Services, memberId, 30m, new DateOnly(2027, 2, 20),
            PaymentMethod.BankTransfer, bankMovementId);

        var cash = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja", openingBalance: 0);
        var cashPaymentId = await AccountStatementTestHelper.SeedFeePaymentAsync(
            factory.Services, memberId, 30m, new DateOnly(2027, 3, 5), PaymentMethod.Cash);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cash, new DateOnly(2027, 3, 5), "Cuota 2027-03",
            30m, feePaymentId: cashPaymentId);

        var result = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 31));

        var bankFee = Assert.Single(
            result.Movements, movement => movement.AccountKind == LedgerExportAccountKind.Bank);
        Assert.Equal(42, bankFee.MemberNumber);
        Assert.Equal("Marta Puig Soler", bankFee.MemberName);
        Assert.Equal("00000000T", bankFee.NationalId);
        Assert.True(bankFee.IsClassified);
        Assert.Equal($"#{bankPaymentId} 2027-02", bankFee.FeePaymentReference);

        var cashFee = Assert.Single(
            result.Movements, movement => movement.AccountKind == LedgerExportAccountKind.Cash);
        Assert.Equal(42, cashFee.MemberNumber);
        Assert.Equal("00000000T", cashFee.NationalId);
        Assert.True(cashFee.IsClassified);
        Assert.Equal($"#{cashPaymentId} 2027-03", cashFee.FeePaymentReference);

        // Las dos cuotas van al grupo «Cuotas de socios» del resumen, no a una
        // categoria del libro.
        var fees = Assert.Single(
            result.Summary,
            line => line.CategoryKind == LedgerExportCategoryKind.MemberFees);
        Assert.Equal(LedgerExportSummaryKind.Income, fees.Kind);
        Assert.Equal(60m, fees.Amount);
        Assert.Null(fees.CategoryName);
    }

    [Fact]
    public async Task Build_IncludesSupportingDocumentNames()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            amount: -12.30m,
            movement: "REBUT",
            details: "FERRETERIA",
            bookingDate: new DateOnly(2027, 2, 11));
        var cash = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja", openingBalance: 0);
        var cashEntryId = await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cash, new DateOnly(2027, 2, 12), "Compra de material", -5m);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.SupportingDocuments.AddRange(
                new SupportingDocument
                {
                    OriginalFileName = "factura-ferreteria.pdf",
                    ContentType = SupportingDocumentFile.Pdf,
                    SizeBytes = 100,
                    StoredFileName = "aaa.pdf",
                    UploadedAtUtc = factory.Time.GetUtcNow().UtcDateTime,
                    BankTransactionId = transactionId,
                },
                new SupportingDocument
                {
                    OriginalFileName = "ticket-material.png",
                    ContentType = SupportingDocumentFile.Png,
                    SizeBytes = 100,
                    StoredFileName = "bbb.png",
                    UploadedAtUtc = factory.Time.GetUtcNow().UtcDateTime,
                    CashEntryId = cashEntryId,
                });
            await db.SaveChangesAsync();
        }

        var result = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        var bank = Assert.Single(
            result.Movements, movement => movement.AccountKind == LedgerExportAccountKind.Bank);
        Assert.Equal("factura-ferreteria.pdf", bank.SupportingDocumentName);

        var cashRow = Assert.Single(
            result.Movements, movement => movement.AccountKind == LedgerExportAccountKind.Cash);
        Assert.Equal("ticket-material.png", cashRow.SupportingDocumentName);
    }

    [Fact]
    public async Task Build_InvalidRange_ThrowsCodedException()
    {
        using var factory = new AsociaWebFactory(_data.Path);

        var exception = await Assert.ThrowsAsync<LedgerExportException>(
            () => BuildAsync(factory, new DateOnly(2027, 3, 1), new DateOnly(2027, 2, 1)));

        Assert.Equal(LedgerExportErrorCode.InvalidRange, exception.Code);
    }

    [Fact]
    public async Task Build_RangeLongerThanTwoYears_ThrowsCodedException()
    {
        using var factory = new AsociaWebFactory(_data.Path);

        // Del 1 de enero de 2025 al 2 de enero de 2027: dos anos y un dia.
        var exception = await Assert.ThrowsAsync<LedgerExportException>(
            () => BuildAsync(factory, new DateOnly(2025, 1, 1), new DateOnly(2027, 1, 2)));

        Assert.Equal(LedgerExportErrorCode.RangeTooLong, exception.Code);

        // Del 1 de enero de 2025 al 31 de diciembre de 2026 si vale.
        var valid = await BuildAsync(
            factory, new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 31));
        Assert.Empty(valid.Movements);
    }

    private static async Task<LedgerExportResult> BuildAsync(
        AsociaWebFactory factory, DateOnly from, DateOnly to)
    {
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ILedgerExportService>();
        return await service.BuildAsync(from, to);
    }

    private static async Task SetNationalIdAsync(
        IServiceProvider services, int memberId, string nationalId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = await db.Members.SingleAsync(m => m.Id == memberId);
        member.NationalId = nationalId;
        await db.SaveChangesAsync();
    }
}
