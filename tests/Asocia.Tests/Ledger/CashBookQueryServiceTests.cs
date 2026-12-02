using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Lecturas de la pagina de caja (tarea 213): cuentas, filtros, saldo
// acumulado, meses, totales, apunte para editar y buscador de socios.
// SQLite real y datos inventados. El FakeTimeProvider fija «hoy» en
// 2027-04-01.
[Collection("LedgerTests")]
public sealed class CashBookQueryServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static ICashBookQueryService Query(IServiceProvider services) =>
        services.GetRequiredService<ICashBookQueryService>();

    [Fact]
    public async Task GetPageAsync_DefaultAccount_NewestFirstWithRunningBalance()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Principal", openingBalance: 100);
        await CashTestHelper.SeedCashAccountAsync(
            factory.Services, name: "Antigua", openingBalance: 0, isActive: false);
        await AddAsync(factory.Services, accountId, new DateOnly(2027, 1, 10), "Cuota de material", 50);
        await AddAsync(factory.Services, accountId, new DateOnly(2027, 1, 20), "Gasolina", -20);
        await AddAsync(factory.Services, accountId, new DateOnly(2027, 2, 5), "Camisetas", 10);
        await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Material", kind: LedgerCategoryKind.Income);

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetPageAsync(new CashBookQuery());

        // Sin caja pedida se usa la primera activa; las dos salen en el filtro.
        Assert.Equal(accountId, page.AccountId);
        Assert.Equal(["Principal", "Antigua"], page.Accounts.Select(a => a.Name).ToArray());
        Assert.Equal(new DateOnly(2027, 4, 1), page.Today);

        // Mas reciente arriba y el saldo acumulado calculado de antiguo a nuevo.
        Assert.Equal(["Camisetas", "Gasolina", "Cuota de material"], page.Rows.Select(r => r.Entry.Description).ToArray());
        Assert.Equal([140m, 130m, 150m], page.Rows.Select(r => r.BalanceAfter).ToArray());
        Assert.Equal(140m, page.CurrentBalance);

        // Sin filtro, los totales son de todo.
        Assert.Equal(60m, page.TotalIncomes);
        Assert.Equal(20m, page.TotalExpenses);
        Assert.Contains("Material", page.Categories.Select(c => c.Name));
    }

    [Fact]
    public async Task GetPageAsync_MonthAndCategoryFilters_ApplyToRowsAndTotals()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services, openingBalance: 0);
        var material = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Material", kind: LedgerCategoryKind.Income);
        var gas = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Gasolina", kind: LedgerCategoryKind.Expense, sortOrder: 20);

        using (var scope = factory.Services.CreateScope())
        {
            var cash = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            await cash.AddEntryAsync(accountId, new DateOnly(2027, 1, 10), "Cuota", 50, material, null);
            await cash.AddEntryAsync(accountId, new DateOnly(2027, 1, 20), "Gasolina", -20, gas, null);
            await cash.AddEntryAsync(accountId, new DateOnly(2027, 2, 5), "Cuota de febrero", 30, material, null);
        }

        using var check = factory.Services.CreateScope();
        var byMonth = await Query(check.ServiceProvider).GetPageAsync(
            new CashBookQuery(Month: new DateOnly(2027, 1, 1)));

        Assert.Equal(2, byMonth.Rows.Count);
        Assert.Equal(50m, byMonth.TotalIncomes);
        Assert.Equal(20m, byMonth.TotalExpenses);
        Assert.Contains(new DateOnly(2027, 2, 1), byMonth.Months);
        Assert.Contains(new DateOnly(2027, 4, 1), byMonth.Months);

        var byCategory = await Query(check.ServiceProvider).GetPageAsync(
            new CashBookQuery(CategoryId: gas));
        var row = Assert.Single(byCategory.Rows);
        Assert.Equal("Gasolina", row.Entry.Description);
        Assert.Equal("Gasolina", row.Category?.Name);
        Assert.Equal(20m, byCategory.TotalExpenses);
        Assert.Equal(0m, byCategory.TotalIncomes);

        var byDates = await Query(check.ServiceProvider).GetPageAsync(
            new CashBookQuery(From: new DateOnly(2027, 1, 15), To: new DateOnly(2027, 1, 31)));
        Assert.Equal("Gasolina", Assert.Single(byDates.Rows).Entry.Description);
    }

    [Fact]
    public async Task GetPageAsync_WithoutAccounts_ReturnsEmptyPage()
    {
        using var factory = new AsociaWebFactory(_data.Path);

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetPageAsync(new CashBookQuery());

        Assert.Null(page.AccountId);
        Assert.Empty(page.Accounts);
        Assert.Empty(page.Rows);
        Assert.Empty(page.Months);
        Assert.Equal(0m, page.CurrentBalance);
        Assert.Equal(new DateOnly(2027, 4, 1), page.Today);
    }

    [Fact]
    public async Task GetPageAsync_UnknownAccount_FallsBackToTheDefault()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);

        using var scope = factory.Services.CreateScope();
        var page = await Query(scope.ServiceProvider).GetPageAsync(
            new CashBookQuery(CashAccountId: 9999));

        Assert.Equal(accountId, page.AccountId);
    }

    [Fact]
    public async Task GetEntryAsync_ReturnsEntryAndOnlyActiveCategories()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var active = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Activa");
        await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Antigua", isActive: false, sortOrder: 20);

        int entryId;
        using (var scope = factory.Services.CreateScope())
        {
            var cash = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            var entry = await cash.AddEntryAsync(
                accountId, new DateOnly(2027, 1, 10), "Gasolina", -20, active, null);
            entryId = entry.Id;
        }

        using var check = factory.Services.CreateScope();
        var form = await Query(check.ServiceProvider).GetEntryAsync(entryId);

        Assert.NotNull(form);
        Assert.Equal("Gasolina", form!.Entry.Description);
        Assert.False(form.Entry.IsFeePayment);
        Assert.Equal("Activa", Assert.Single(form.Categories).Name);

        Assert.Null(await Query(check.ServiceProvider).GetEntryAsync(9999));
    }

    [Fact]
    public async Task GetPageAsync_FeePaymentRow_ShowsMemberNameFromPayment()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var cash = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            await cash.RecordFeeCashPaymentAsync(
                memberId, new DateOnly(2027, 4, 1), 30, new DateOnly(2027, 4, 5), accountId, memberId);
        }

        using var check = factory.Services.CreateScope();
        var page = await Query(check.ServiceProvider).GetPageAsync(
            new CashBookQuery(CashAccountId: accountId));
        var row = Assert.Single(page.Rows);
        Assert.True(row.Entry.IsFeePayment);
        Assert.Equal("Marta Puig Soler", row.MemberName);
        Assert.StartsWith("Cuota", row.Entry.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchFeeMembersAsync_FindsByNameAliasOrNumber_WithMonths()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);
        var second = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "otra@example.org", number: 8, firstName: "Nuria", lastName: "Vila");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.Id == second);
            member.Alias = "Nuri";
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        using var check = factory.Services.CreateScope();
        var query = Query(check.ServiceProvider);

        var byName = await query.SearchFeeMembersAsync("marta", new DateOnly(2027, 4, 1));
        var found = Assert.Single(byName);
        Assert.Equal(memberId, found.MemberId);
        Assert.True(found.HasMonthlyFee);
        Assert.NotEmpty(found.Months);
        Assert.Contains(found.Months, m => m.Suggested);

        var byAlias = Assert.Single(await query.SearchFeeMembersAsync("Nuri", new DateOnly(2027, 4, 1)));
        Assert.Equal(second, byAlias.MemberId);
        // Sin cuota mensual configurada, el socio sale igual pero sin meses.
        Assert.False(byAlias.HasMonthlyFee);
        Assert.Empty(byAlias.Months);

        var byNumber = Assert.Single(await query.SearchFeeMembersAsync("7", new DateOnly(2027, 4, 1)));
        Assert.Equal(memberId, byNumber.MemberId);

        Assert.Empty(await query.SearchFeeMembersAsync("   ", new DateOnly(2027, 4, 1)));
    }

    private static async Task AddAsync(
        IServiceProvider services, int accountId, DateOnly date, string description, decimal amount)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICashBookService>();
        await service.AddEntryAsync(accountId, date, description, amount, null, null);
    }
}
