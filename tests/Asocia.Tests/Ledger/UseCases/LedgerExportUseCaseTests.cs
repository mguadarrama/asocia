using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.UseCases;

// LedgerExportService de Core con lecturas falsas: rango, preparación de
// cada movimiento, orden y resumen. LedgerExportServiceTests y
// LedgerExportApiTests prueban lo mismo contra SQLite.
public sealed class LedgerExportUseCaseTests
{
    private static readonly DateOnly From = new(2027, 1, 1);
    private static readonly DateOnly To = new(2027, 12, 31);

    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task InvalidRange_IsRejectedWithoutReading()
    {
        var reversed = await Assert.ThrowsAsync<LedgerExportException>(() =>
            _world.LedgerExportService().BuildAsync(To, From));
        var tooLong = await Assert.ThrowsAsync<LedgerExportException>(() =>
            _world.LedgerExportService().BuildAsync(From, From.AddYears(LedgerExportService.MaxYears)));

        Assert.Equal(LedgerExportErrorCode.InvalidRange, reversed.Code);
        Assert.Equal(LedgerExportErrorCode.RangeTooLong, tooLong.Code);
        Assert.Empty(_world.ExportQueries.Calls);
    }

    // El último día que cabe en el límite de años sí vale.
    [Fact]
    public async Task RangeOfExactlyTheMaximum_IsAccepted()
    {
        var last = From.AddYears(LedgerExportService.MaxYears).AddDays(-1);

        var result = await _world.LedgerExportService().BuildAsync(From, last);

        Assert.Equal(last, result.To);
        Assert.Empty(result.Movements);
    }

    [Fact]
    public async Task Movements_ArePreparedAndOrdered()
    {
        var queries = _world.ExportQueries;
        queries.Categories.Add(new LedgerCategoryItem(1, "Aigua", LedgerCategoryKind.Expense, 10, true));
        queries.Categories.Add(new LedgerCategoryItem(2, "Traspassos", LedgerCategoryKind.Transfer, 20, false));
        queries.BankRows.Add(new LedgerExportBankRow(10, new DateOnly(2027, 3, 2), " REBUT ", " AIGUA ", -30m, 1, "Compte B"));
        queries.BankRows.Add(new LedgerExportBankRow(11, new DateOnly(2027, 3, 1), "TRANSF", "", 45m, null, "Compte B"));
        queries.BankPayments[11] =
        [
            new LedgerExportPaymentRow(901, "Quota de març", 7, "Persona", "Inventada", "00000000T"),
            new LedgerExportPaymentRow(902, " ", 7, "Persona", "Inventada", "00000000T"),
        ];
        queries.BankDocumentNames[10] = "factura.pdf, rebut.pdf";
        queries.CashRows.Add(new LedgerExportCashRow(20, new DateOnly(2027, 3, 2), "Al banc", -50m, 2, null, "Caixa"));
        queries.CashRows.Add(new LedgerExportCashRow(21, new DateOnly(2027, 3, 2), "Cuota marzo", 20m, null, 903, "Caixa"));
        queries.CashRows.Add(new LedgerExportCashRow(22, new DateOnly(2027, 3, 3), "Sense classificar", -4m, 99, null, "Caixa"));
        queries.CashPayments[903] = new LedgerExportPaymentRow(903, "Quota de març", 8, " Altra ", "Persona ", null);

        var result = await _world.LedgerExportService().BuildAsync(From, To);

        Assert.Equal([(From, To)], _world.ExportQueries.Calls);
        Assert.Equal(
            ["TRANSF", "REBUT - AIGUA", "Al banc", "Cuota marzo", "Sense classificar"],
            result.Movements.Select(m => m.Concept));

        var fee = result.Movements[0];
        Assert.Equal(LedgerExportAccountKind.Bank, fee.AccountKind);
        Assert.Equal(LedgerExportDirection.Income, fee.Direction);
        Assert.Equal(7, fee.MemberNumber);
        Assert.Equal("Persona Inventada", fee.MemberName);
        Assert.Equal("#901 Quota de març, #902", fee.FeePaymentReference);
        Assert.True(fee.IsClassified);
        Assert.True(fee.IsMemberFee);

        var water = result.Movements[1];
        Assert.Equal("Aigua", water.CategoryName);
        Assert.Equal("factura.pdf, rebut.pdf", water.SupportingDocumentName);
        Assert.Equal(LedgerExportDirection.Expense, water.Direction);

        var transfer = result.Movements[2];
        Assert.True(transfer.IsTransfer);

        var cashFee = result.Movements[3];
        Assert.Equal("Altra  Persona", cashFee.MemberName);
        Assert.Equal("#903 Quota de març", cashFee.FeePaymentReference);

        var unknownCategory = result.Movements[4];
        Assert.Null(unknownCategory.CategoryName);
        Assert.True(unknownCategory.IsClassified);
    }

    [Fact]
    public async Task Summary_GroupsByCategoryFeesUnclassifiedAndTransfers()
    {
        var queries = _world.ExportQueries;
        queries.Categories.Add(new LedgerCategoryItem(1, "Aigua", LedgerCategoryKind.Expense, 10, true));
        queries.Categories.Add(new LedgerCategoryItem(2, "Traspassos", LedgerCategoryKind.Transfer, 20, true));
        queries.BankRows.Add(new LedgerExportBankRow(1, new DateOnly(2027, 2, 1), "A", "", -30m, 1, "B"));
        queries.BankRows.Add(new LedgerExportBankRow(2, new DateOnly(2027, 2, 2), "B", "", -10m, 1, "B"));
        queries.BankRows.Add(new LedgerExportBankRow(3, new DateOnly(2027, 2, 3), "C", "", 25m, null, "B"));
        queries.BankPayments[3] = [new LedgerExportPaymentRow(5, "Quota", 1, "P", "I", null)];
        queries.BankRows.Add(new LedgerExportBankRow(4, new DateOnly(2027, 2, 4), "D", "", -7m, null, "B"));
        queries.CashRows.Add(new LedgerExportCashRow(5, new DateOnly(2027, 2, 5), "E", 50m, 2, null, "C"));
        queries.CashRows.Add(new LedgerExportCashRow(6, new DateOnly(2027, 2, 6), "F", -50m, 2, null, "C"));
        queries.CashRows.Add(new LedgerExportCashRow(7, new DateOnly(2027, 2, 7), "G", -20m, 2, null, "C"));

        var result = await _world.LedgerExportService().BuildAsync(From, To);

        Assert.Equal(
            [
                new LedgerExportSummaryLine(LedgerExportCategoryKind.MemberFees, null, LedgerExportSummaryKind.Income, 25m),
                new LedgerExportSummaryLine(LedgerExportCategoryKind.Category, "Aigua", LedgerExportSummaryKind.Expense, 40m),
                new LedgerExportSummaryLine(LedgerExportCategoryKind.Unclassified, null, LedgerExportSummaryKind.Expense, 7m),
                new LedgerExportSummaryLine(LedgerExportCategoryKind.Category, "Traspassos", LedgerExportSummaryKind.Transfer, -20m),
            ],
            result.Summary);
    }

    [Fact]
    public async Task EmptyRange_GivesEmptyResult()
    {
        var result = await _world.LedgerExportService().BuildAsync(From, To);

        Assert.Equal(From, result.From);
        Assert.Equal(To, result.To);
        Assert.Empty(result.Movements);
        Assert.Empty(result.Summary);
    }
}
