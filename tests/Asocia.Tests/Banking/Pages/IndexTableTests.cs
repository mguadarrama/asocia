using System.Globalization;
using System.Text.RegularExpressions;
using Asocia.Core.Banking;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking.Reconciliation;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Pages;

// Tabla de movimientos: que dice «Asignado a» en cada estado, fecha valor,
// filtros, busqueda por socio o categoria, totales de todo lo filtrado y
// escapado del texto que viene del banco o de la base de datos.
public sealed class IndexTableTests : IDisposable
{
    private static readonly CultureInfo Spanish = new("es");

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task AssignedColumn_ShowsMemberCategoryOrNextAction()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);

        var matched = await BankingPagesHelper.SeedMatchedIncomeAsync(
            factory.Services, accountId, alias: "Sebas", firstName: "Sebastià", lastName: "Puig Soler");
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(factory.Services, "Mantenimiento");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -40m, BankTransactionStatus.Categorized,
            details: "FACTURA MANTENIMENT", categoryId: categoryId);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 25m, BankTransactionStatus.NotAFee, details: "DONATIU");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -5m, BankTransactionStatus.Ignored, details: "MOVIMENT IGNORAT");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 30m, movement: "TRANSFER", details: "INGRES NOU");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -15m, movement: "REBUT", details: "DESPESA NOVA");

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, $"/Banking?accountId={accountId}");

        var matchedRow = RowWith(html, "QUOTA");
        Assert.Contains("Sebas", matchedRow, StringComparison.Ordinal);
        Assert.Contains("Sebastià Puig Soler", matchedRow, StringComparison.Ordinal);
        Assert.Contains($"/Members/Details/{matched.MemberId}", matchedRow, StringComparison.Ordinal);
        Assert.Contains("marzo y abril 2027", matchedRow, StringComparison.Ordinal);

        var categoryRow = RowWith(html, "FACTURA MANTENIMENT");
        Assert.Contains("Mantenimiento", categoryRow, StringComparison.Ordinal);
        Assert.Contains($"/Ledger/Movements?categoryId={categoryId}", categoryRow, StringComparison.Ordinal);

        var notAFeeRow = RowWith(html, "DONATIU");
        Assert.Contains("No es cuota", notAFeeRow, StringComparison.Ordinal);
        Assert.Contains("/Ledger/Classify", notAFeeRow, StringComparison.Ordinal);
        Assert.Contains("Clasificar", notAFeeRow, StringComparison.Ordinal);

        var ignoredRow = RowWith(html, "MOVIMENT IGNORAT");
        Assert.Contains("Ignorado", ignoredRow, StringComparison.Ordinal);

        var incomeRow = RowWith(html, "INGRES NOU");
        Assert.Contains("Revisar", incomeRow, StringComparison.Ordinal);
        Assert.Contains($"/Banking/Reconcile?accountId={accountId}", incomeRow, StringComparison.Ordinal);

        var expenseRow = RowWith(html, "DESPESA NOVA");
        Assert.Contains("Clasificar", expenseRow, StringComparison.Ordinal);
        Assert.Contains($"/Ledger/Classify?accountId={accountId}", expenseRow, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValueDate_OnlyAppearsWhenItDiffersFromBookingDate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);

        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 10m, details: "MATEIX DIA",
            bookingDate: new DateOnly(2027, 3, 12), valueDate: new DateOnly(2027, 3, 12));
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 20m, details: "DIA VALOR",
            bookingDate: new DateOnly(2027, 3, 12), valueDate: new DateOnly(2027, 3, 10));

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, $"/Banking?accountId={accountId}");

        Assert.DoesNotContain("valor:", RowWith(html, "MATEIX DIA"), StringComparison.Ordinal);
        Assert.Contains(
            "valor: " + new DateOnly(2027, 3, 10).ToString("d", Spanish),
            RowWith(html, "DIA VALOR"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusFilter_Categorized_ShowsOnlyClassifiedMovements()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(factory.Services, "Seguros");

        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -40m, BankTransactionStatus.Categorized,
            details: "FACTURA CLASSIFICADA", categoryId: categoryId);
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -10m, details: "PENDENT DE CLASSIFICAR");

        var html = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking?accountId={accountId}&status=Categorized");

        Assert.Contains("FACTURA CLASSIFICADA", html, StringComparison.Ordinal);
        Assert.DoesNotContain("PENDENT DE CLASSIFICAR", html, StringComparison.Ordinal);
        var categorizedOption = Regex.Match(html, "<option[^>]*value=\"Categorized\"[^>]*>").Value;
        Assert.Contains("selected", categorizedOption, StringComparison.Ordinal);
        Assert.Contains("Clasificados", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_FindsAssignedMemberAliasAndCategoryName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);

        await BankingPagesHelper.SeedMatchedIncomeAsync(
            factory.Services, accountId, alias: "Sebas", firstName: "Sebastià", lastName: "Puig");
        await BankingPagesHelper.SeedMatchedIncomeAsync(
            factory.Services, accountId, alias: "Laia", firstName: "Laia", lastName: "Font");
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(factory.Services, "Mantenimiento");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, -40m, BankTransactionStatus.Categorized,
            details: "FACTURA DEL LOCAL", categoryId: categoryId);

        var byAlias = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking?accountId={accountId}&q=Sebas");
        Assert.Contains("Sebas", byAlias, StringComparison.Ordinal);
        Assert.DoesNotContain("Laia Font", byAlias, StringComparison.Ordinal);
        Assert.DoesNotContain("FACTURA DEL LOCAL", byAlias, StringComparison.Ordinal);

        var byName = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking?accountId={accountId}&q=Laia");
        Assert.Contains("Laia Font", byName, StringComparison.Ordinal);
        Assert.DoesNotContain("Sebastià", byName, StringComparison.Ordinal);

        var byCategory = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Banking?accountId={accountId}&q=Mantenimiento");
        Assert.Contains("FACTURA DEL LOCAL", byCategory, StringComparison.Ordinal);
        Assert.DoesNotContain("Laia Font", byCategory, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Totals_CountAllFilteredMovementsAcrossPages()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);

        // 105 ingresos de 10 EUR y 5 gastos de 5 EUR: dos paginas.
        await BankingPagesHelper.SeedMatchedBatchAsync(factory.Services, accountId, 105, amount: 10m);
        for (var i = 0; i < 5; i++)
        {
            await BankingPagesHelper.SeedTransactionAsync(
                factory.Services, accountId, -5m, movement: "REBUT", details: $"DESPESA {i:00}");
        }

        foreach (var page in new[] { 1, 2 })
        {
            var html = await MembersTestHelper.GetStringAsync(
                client, treasurerId, $"/Banking?accountId={accountId}&page={page}");

            Assert.Contains($"Página {page} de 2", html, StringComparison.Ordinal);
            Assert.Contains(Money(1050m), html, StringComparison.Ordinal);
            Assert.Contains(Money(25m), html, StringComparison.Ordinal);
            Assert.Contains(Money(1025m), html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Table_EncodesBankTextAliasAndCategoryName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);

        await BankingPagesHelper.SeedMatchedIncomeAsync(
            factory.Services,
            accountId,
            alias: "<script>alert('alias')</script>",
            firstName: "\"><img src=x onerror=alert('nom')>",
            lastName: "Exemple");
        var categoryId = await BankingPagesHelper.SeedCategoryAsync(
            factory.Services, "<script>alert('categoria')</script>");
        await BankingPagesHelper.SeedTransactionAsync(
            factory.Services,
            accountId,
            -40m,
            BankTransactionStatus.Categorized,
            movement: "<script>alert('moviment')</script>",
            details: "\"><img src=x onerror=alert('dades')>",
            categoryId: categoryId);

        var response = await MembersTestHelper.SendAsync(
            client, HttpMethod.Get, $"/Banking?accountId={accountId}", treasurerId);
        response.EnsureSuccessStatusCode();
        var raw = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("<script>alert", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x onerror", raw, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Page_LoadsMembersAndCategories_WithFixedNumberOfQueries()
    {
        var counter = new CountingCommandInterceptor();
        using var baseFactory = new AsociaWebFactory(_data.Path);
        using var factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddDbContext<AsociaDbContext>((_, options) => options.AddInterceptors(counter))));
        var client = factory.CreateClient();
        var treasurerId = await SeedTreasurerAsync(factory.Services);

        var smallAccount = await BankingPagesHelper.SeedAccountAsync(
            factory.Services, "Cuenta pequeña", "ES0000000000000000000001");
        var bigAccount = await BankingPagesHelper.SeedAccountAsync(
            factory.Services, "Cuenta grande", "ES0000000000000000000002");
        await BankingPagesHelper.SeedMatchedBatchAsync(factory.Services, smallAccount, 10);
        await BankingPagesHelper.SeedMatchedBatchAsync(factory.Services, bigAccount, 100);

        var smallUrl = $"/Banking?accountId={smallAccount}";
        var bigUrl = $"/Banking?accountId={bigAccount}";

        // Calentamiento: compilacion Razor, JIT y planes de consulta.
        _ = await MembersTestHelper.GetStringAsync(client, treasurerId, smallUrl);
        _ = await MembersTestHelper.GetStringAsync(client, treasurerId, bigUrl);

        counter.Reset();
        _ = await MembersTestHelper.GetStringAsync(client, treasurerId, smallUrl);
        var smallQueries = counter.Count;

        counter.Reset();
        _ = await MembersTestHelper.GetStringAsync(client, treasurerId, bigUrl);
        var bigQueries = counter.Count;

        Assert.True(smallQueries > 0, "El contador de consultas no ha visto ninguna consulta.");
        Assert.True(
            Math.Abs(bigQueries - smallQueries) <= 2,
            $"Las consultas crecen con las filas: {smallQueries} con 10 y {bigQueries} con 100.");
    }

    private static async Task<int> SeedTreasurerAsync(IServiceProvider services) =>
        await MembersTestHelper.SeedMemberAsync(
            services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);

    private static string RowWith(string html, string text)
    {
        var row = Regex.Matches(html, "<tr[^>]*>(?<row>.*?)</tr>", RegexOptions.Singleline)
            .Select(match => match.Groups["row"].Value)
            .FirstOrDefault(value => value.Contains(text, StringComparison.Ordinal));

        Assert.True(row is not null, $"No se encontro ninguna fila con «{text}».");
        return row!;
    }

    private static string Money(decimal value) => value.ToString("N2", Spanish) + " €";
}
