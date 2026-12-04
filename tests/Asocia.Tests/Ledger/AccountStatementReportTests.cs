using System.Net;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Informe «Estado de cuentas»: saldos del banco a partir de los saldos
// importados, saldo de la caja, resumen mensual que cuadra, traspasos fuera
// de ingresos y gastos, cuotas de socios, sin clasificar y permisos.
// Datos inventados.
[Collection("LedgerTests")]
public sealed class AccountStatementReportTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static HttpClient NewClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<AccountStatementReport> BuildAsync(
        AsociaWebFactory factory, DateOnly from, DateOnly to)
    {
        using var scope = factory.Services.CreateScope();
        var report = scope.ServiceProvider.GetRequiredService<IAccountStatementReport>();
        return await report.BuildAsync(from, to);
    }

    // Saldo inicial: el del ultimo movimiento anterior al periodo.
    [Fact]
    public async Task OpeningBalance_UsesLastMovementBeforePeriod()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(factory.Services);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 1, 10), 100, 1100);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 1, 20), -50, 1050);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 5), 30, 1080);

        var report = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(1050, report.OpeningBank);
        Assert.Equal(1080, report.ClosingBank);
        var month = Assert.Single(report.Months);
        Assert.Equal(30, month.BankIncomes);
        Assert.Equal(0, month.BankExpenses);
        Assert.Empty(report.Warnings);
    }

    // Sin movimiento anterior: el saldo se despeja del primer movimiento del
    // periodo (su Balance menos su Amount).
    [Fact]
    public async Task OpeningBalance_WithoutEarlierMovement_UsesFirstOfPeriod()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(factory.Services);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 5), 100, 1100);

        var report = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(1000, report.OpeningBank);
        Assert.Equal(1100, report.ClosingBank);
    }

    // Varios movimientos del mismo dia guardados en desorden de Id: la
    // cadena de saldos manda y el ultimo del dia es el que cierra.
    [Fact]
    public async Task OpeningBalance_SameDayInIdOrder_UsesBalanceChain()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(factory.Services);
        // Id 1: +100 -> 1100; Id 2: +25 -> 1075; Id 3: -50 -> 1050.
        // Por Id el ultimo seria el 3 (1050), pero la cadena acaba en el 2.
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 100, 1100);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 25, 1075);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), -50, 1050);

        var report = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(1000, report.OpeningBank);
        Assert.Equal(1075, report.ClosingBank);
        Assert.DoesNotContain(
            report.Warnings,
            w => w.Kind == AccountStatementWarningKind.BankChainNotReconstructed);

        // Y cuadra: 1000 + 125 - 50 = 1075.
        var month = Assert.Single(report.Months);
        Assert.Equal(125, month.BankIncomes);
        Assert.Equal(50, month.BankExpenses);
    }

    // El cierre no depende del Id: con movimientos desordenados dentro del
    // día, el saldo de cierre (a mitad de periodo y al final) lo decide la
    // cadena de saldos.
    [Fact]
    public async Task ClosingBalance_FollowsBalanceChain_WhenIdsAreOutOfOrder()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(factory.Services);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 1, 10), 100, 1100);
        // Día 3 de febrero, en orden de Id 1200, 1175, 1225:
        // la cadena real es 1200 -> 1225 -> 1175, así que cierra el Id 2.
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 100, 1200);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), -50, 1175);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 25, 1225);

        var partial = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 5));

        Assert.Equal(1100, partial.OpeningBank);
        Assert.Equal(1175, partial.ClosingBank);
        Assert.DoesNotContain(
            partial.Warnings,
            w => w.Kind == AccountStatementWarningKind.BankChainNotReconstructed);

        // Un movimiento posterior cambia el cierre, no el orden del día.
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 10), -25, 1150);

        var full = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(1100, full.OpeningBank);
        Assert.Equal(1150, full.ClosingBank);
        var month = Assert.Single(full.Months);
        Assert.Equal(125, month.BankIncomes);
        Assert.Equal(75, month.BankExpenses);
        Assert.Equal(full.OpeningBank + month.Incomes - month.Expenses, full.ClosingBank);
    }

    // Si la cadena no se puede reconstruir, se ordena por Id y se avisa.
    [Fact]
    public async Task BalanceChain_WhenNotReconstructable_WarnsAndFallsBackToId()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(
            factory.Services, name: "Cuenta rara");
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 10, 1010);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 20, 1010);

        var report = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Contains(
            report.Warnings,
            w => w.Kind == AccountStatementWarningKind.BankChainNotReconstructed
                && w.AccountName == "Cuenta rara");
    }

    // Un movimiento sin Balance se avisa: el saldo puede no ser exacto.
    [Fact]
    public async Task BalanceNull_Warns()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(
            factory.Services, name: "Cuenta sin saldo");
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2027, 2, 3), 10, balance: null);

        var report = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Contains(
            report.Warnings,
            w => w.Kind == AccountStatementWarningKind.BankBalanceMissing
                && w.AccountName == "Cuenta sin saldo");
    }

    // La caja sale del saldo de apertura y sus apuntes: el inicial es el del
    // dia anterior al periodo.
    [Fact]
    public async Task CashBalances_UseOpeningAndEntries()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var cashAccountId = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja", openingBalance: 100,
            openingDate: new DateOnly(2027, 1, 1));
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2027, 1, 10), "Cuota de material", 50);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2027, 2, 5), "Gasolina", -20);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2027, 2, 20), "Venta de camisetas", 10);

        var report = await BuildAsync(factory, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(150, report.OpeningCash);
        Assert.Equal(140, report.ClosingCash);
        var month = Assert.Single(report.Months);
        Assert.Equal(10, month.CashIncomes);
        Assert.Equal(20, month.CashExpenses);
    }

    // Cuadre completo: rango que cruza el cambio de ano, con traspasos,
    // cuotas de socios, categorias y movimientos sin clasificar.
    [Fact]
    public async Task MonthlySummary_BalancesInEveryMonth_AndTransfersStayOutOfIncomes()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia.informe@example.org", number: 31);

        var bankAccountId = await AccountStatementTestHelper.SeedBankAccountAsync(factory.Services);
        var cashAccountId = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Caja", openingBalance: 100,
            openingDate: new DateOnly(2026, 10, 1));

        var insurance = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Seguros", kind: LedgerCategoryKind.Expense);
        var electricity = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Luz", kind: LedgerCategoryKind.Expense, sortOrder: 20);
        var grant = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Subvención", kind: LedgerCategoryKind.Income, sortOrder: 30);
        var transfer = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Traspaso", kind: LedgerCategoryKind.Transfer, sortOrder: 40);

        // Ancla anterior al periodo: saldo 1.000 el 20/10/2026.
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2026, 10, 20), 1000, 1000);

        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2026, 11, 5), 200, 1200,
            movement: "INGRES", details: "SUBVENCIO", categoryId: grant);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2026, 11, 10), -50, 1150,
            movement: "REBUT", details: "ASSEGURANCA", categoryId: insurance);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2026, 11, 20), -100, 1050,
            movement: "REINTEGRAMENT", details: "CAPSA FORT", categoryId: transfer);

        var bankFeeId = await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2026, 12, 1), 30, 1080,
            status: BankTransactionStatus.Matched, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER");
        await AccountStatementTestHelper.SeedFeePaymentAsync(
            factory.Services, memberId, 30, new DateOnly(2026, 12, 1),
            PaymentMethod.BankTransfer, bankTransactionId: bankFeeId);

        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2027, 1, 15), -200, 880,
            movement: "REBUT", details: "ELECTRICITAT", categoryId: electricity);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, bankAccountId, new DateOnly(2027, 2, 10), 40, 920,
            movement: "INGRES", details: "DONATIU");

        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2026, 11, 25), "Ingreso al banco", 100,
            categoryId: transfer);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2026, 12, 5), "Recibo de luz", -20,
            categoryId: electricity);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2027, 1, 10), "Venta de camisetas", 30);
        var cashFeePaymentId = await AccountStatementTestHelper.SeedFeePaymentAsync(
            factory.Services, memberId, 30, new DateOnly(2027, 2, 15), PaymentMethod.Cash);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2027, 2, 15), "Cuota 2027-02 · Marta",
            30, feePaymentId: cashFeePaymentId);
        await AccountStatementTestHelper.SeedCashEntryAsync(
            factory.Services, cashAccountId, new DateOnly(2027, 2, 20), "Gasolina", -10);

        var report = await BuildAsync(
            factory, new DateOnly(2026, 11, 1), new DateOnly(2027, 2, 28));

        Assert.Equal(1000, report.OpeningBank);
        Assert.Equal(920, report.ClosingBank);
        Assert.Equal(100, report.OpeningCash);
        Assert.Equal(230, report.ClosingCash);
        Assert.Equal(1100, report.OpeningTotal);
        Assert.Equal(1150, report.ClosingTotal);

        Assert.Equal(4, report.Months.Count);

        // Cada mes cuadra con el anterior: inicial + ingresos - gastos +
        // traspasos = saldo final. Y el total tambien.
        var running = report.OpeningTotal;
        foreach (var month in report.Months)
        {
            Assert.Equal(running + month.Incomes - month.Expenses + month.Transfers, month.Closing);
            running = month.Closing;
        }

        Assert.Equal(running, report.ClosingTotal);

        var november = report.Months[0];
        Assert.Equal(new DateOnly(2026, 11, 1), november.Month);
        // Los 100 del traspaso no son ingreso ni gasto: van a su columna.
        Assert.Equal(200, november.BankIncomes);
        Assert.Equal(50, november.BankExpenses);
        Assert.Equal(-100, november.BankTransfers);
        Assert.Equal(0, november.CashIncomes);
        Assert.Equal(100, november.CashTransfers);
        Assert.Equal(0, report.Transfers);

        // Cuotas de socios: el ingreso Matched del banco y el cobro en
        // efectivo, juntos.
        var memberFees = Assert.Single(
            report.IncomeTotals, t => t.Kind == CategoryTotalKind.MemberFees);
        Assert.Equal(60, memberFees.Amount);

        // Ingresos por categoria y sin clasificar (40 del banco + 30 de caja).
        Assert.Contains(
            report.IncomeTotals,
            t => t.Kind == CategoryTotalKind.Category && t.Name == "Subvención" && t.Amount == 200);
        Assert.Contains(
            report.IncomeTotals,
            t => t.Kind == CategoryTotalKind.Unclassified && t.Amount == 70);
        Assert.DoesNotContain(
            report.IncomeTotals, t => t.Name == "Traspaso");

        // Gastos por categoria y sin clasificar (10 de caja).
        Assert.Contains(
            report.ExpenseTotals,
            t => t.Kind == CategoryTotalKind.Category && t.Name == "Luz" && t.Amount == 220);
        Assert.Contains(
            report.ExpenseTotals,
            t => t.Kind == CategoryTotalKind.Category && t.Name == "Seguros" && t.Amount == 50);
        Assert.Contains(
            report.ExpenseTotals,
            t => t.Kind == CategoryTotalKind.Unclassified && t.Amount == 10);

        // Detalle por mes: los movimientos llevan socio y meses o categoria.
        var december = Assert.Single(
            report.Details, d => d.Month == new DateOnly(2026, 12, 1));
        var feeRow = Assert.Single(december.BankMovements);
        Assert.Null(feeRow.MemberAlias);
        Assert.Equal("Marta Puig Soler", feeRow.MemberFullName);
        Assert.Equal("2026-12", Assert.Single(feeRow.CoverageConcepts));

        var novemberDetail = Assert.Single(
            report.Details, d => d.Month == new DateOnly(2026, 11, 1));
        Assert.Equal(3, novemberDetail.BankMovements.Count);
        Assert.Single(novemberDetail.CashMovements);
        Assert.Equal("Luz", Assert.Single(
            report.Details, d => d.Month == new DateOnly(2026, 12, 1)).CashMovements[0].CategoryName);
    }

    [Fact]
    public async Task SingleMonthRange_ReturnsOnlyThatMonth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await AccountStatementTestHelper.SeedBankAccountAsync(factory.Services);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2026, 5, 10), 100, 1100);
        await AccountStatementTestHelper.SeedTransactionAsync(
            factory.Services, accountId, new DateOnly(2026, 6, 10), 100, 1200);

        var report = await BuildAsync(factory, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30));

        var month = Assert.Single(report.Months);
        Assert.Equal(new DateOnly(2026, 6, 1), month.Month);
        Assert.Equal(100, month.BankIncomes);
        Assert.Equal(1100, report.OpeningBank);
        Assert.Equal(1200, report.ClosingBank);
    }

}
