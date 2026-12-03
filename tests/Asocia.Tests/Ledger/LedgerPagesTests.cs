using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking.Reconciliation;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Asocia.Web.Pages.Fees.Charges;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Paginas del libro de caja: autorizacion, antiforgery, XSS, sugerencias,
// clasificacion y totales. Datos inventados.
[Collection("LedgerTests")]
public sealed class LedgerPagesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Theory]
    [InlineData("/Ledger/Classify")]
    [InlineData("/Ledger/Movements")]
    [InlineData("/Ledger/Rules")]
    [InlineData("/Ledger/Categories")]
    [InlineData("/Ledger/Categories/Create")]
    [InlineData("/Ledger/Categories/Edit?id=1")]
    public async Task Get_AsSecretary_IsForbidden(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var secretaryId = await SeedAsync(factory.Services, AppRole.Secretary);

        var response = await MembersTestHelper.SendAsync(client, HttpMethod.Get, url, secretaryId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/Ledger/Classify?handler=Classify")]
    [InlineData("/Ledger/Classify?handler=Undo")]
    [InlineData("/Ledger/Classify?handler=ApplyAll")]
    [InlineData("/Ledger/Movements?handler=ChangeCategory")]
    [InlineData("/Ledger/Movements?handler=RemoveCategory")]
    [InlineData("/Ledger/Rules?handler=ChangeCategory")]
    [InlineData("/Ledger/Rules?handler=Delete")]
    [InlineData("/Ledger/Categories?handler=ToggleActive")]
    [InlineData("/Ledger/Categories/Create")]
    [InlineData("/Ledger/Categories/Edit?id=1")]
    public async Task Post_AsSecretary_IsForbidden(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var secretaryId = await SeedAsync(factory.Services, AppRole.Secretary);

        using var content = new FormUrlEncodedContent([]);
        using var request = MembersTestHelper.Authed(HttpMethod.Post, url, secretaryId);
        request.Content = content;
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/Ledger/Classify?handler=Classify")]
    [InlineData("/Ledger/Classify?handler=ApplyAll")]
    [InlineData("/Ledger/Movements?handler=RemoveCategory")]
    [InlineData("/Ledger/Rules?handler=Delete")]
    [InlineData("/Ledger/Rules?handler=ChangeCategory")]
    [InlineData("/Ledger/Categories?handler=ToggleActive")]
    [InlineData("/Ledger/Categories/Create")]
    [InlineData("/Ledger/Categories/Edit?id=1")]
    public async Task Post_WithoutAntiforgeryToken_IsRejected(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);

        using var content = new FormUrlEncodedContent([]);
        using var request = MembersTestHelper.Authed(HttpMethod.Post, url, treasurerId);
        request.Content = content;
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // El texto del banco y el nombre de la categoria se codifican en la
    // tarjeta y en la tira de htmx: nunca se interpreta el HTML.
    [Fact]
    public async Task ClassifyPage_EncodesMovementDetailsAndCategoryName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "<script>alert('categoria')</script>");
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            -40m,
            movement: "<script>alert('moviment')</script>",
            details: "\"><img src=x onerror=alert('dades')>");

        var getResponse = await MembersTestHelper.SendAsync(client, HttpMethod.Get, "/Ledger/Classify", treasurerId);
        getResponse.EnsureSuccessStatusCode();
        var html = await getResponse.Content.ReadAsStringAsync();

        Assert.DoesNotContain("<script>alert", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x onerror", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert", html, StringComparison.Ordinal);

        // La tira de «Clasificado como» es un parcial de htmx: tambien
        // escapa el nombre de la categoria.
        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client,
            treasurerId,
            "/Ledger/Classify?handler=Classify",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", (await FirstTransactionIdAsync(factory.Services)).ToString()),
                new("categoryId", categoryId.ToString()),
                new("learn", nameof(RuleScope.None)),
            });
        response.EnsureSuccessStatusCode();
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<script>alert", raw, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert", raw, StringComparison.Ordinal);
    }

    // Al deshacer, el parcial de la tarjeta vuelve a escapar el texto.
    [Fact]
    public async Task UndoPartial_EncodesMovementAndDetails()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services,
            -40m,
            BankTransactionStatus.Categorized,
            movement: "<script>alert('moviment')</script>",
            details: "<img src=x onerror=alert('dades')>",
            categoryId: categoryId);

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client,
            treasurerId,
            "/Ledger/Classify?handler=Undo",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
            });

        response.EnsureSuccessStatusCode();
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<script>alert", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x onerror", raw, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert", raw, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClassifyPage_ShowsSuggestedCategory_AndClassifiesWithHtmx()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var categoryId = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Gastos bancarios");
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -132.50m, movement: "REBUT", details: "ASSEGURANCA LOCAL");

        // Se aprende una regla clasificando el primero.
        var first = await ReconcileTestHelper.PostHtmxFormAsync(
            client,
            treasurerId,
            "/Ledger/Classify?handler=Classify",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
                new("categoryId", categoryId.ToString()),
                new("learn", nameof(RuleScope.MovementOnly)),
            });
        first.EnsureSuccessStatusCode();
        Assert.Contains("Clasificado como Gastos bancarios", await MembersTestHelper.ReadHtmlAsync(first), StringComparison.Ordinal);

        var secondId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -95m, movement: "REBUT", details: "ASSEGURANCA PARCELA");
        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Ledger/Classify");

        Assert.Contains("Sugerida por regla", html, StringComparison.Ordinal);
        Assert.Contains("Gastos bancarios", html, StringComparison.Ordinal);
        Assert.Contains("ASSEGURANCA PARCELA", html, StringComparison.Ordinal);

        // Aplicar todas las sugerencias clasifica el resto.
        var applyAll = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Classify?handler=ApplyAll",
            new Dictionary<string, string?>());
        Assert.Equal(HttpStatusCode.Redirect, applyAll.StatusCode);

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, secondId);
        Assert.Equal(BankTransactionStatus.Categorized, transaction.Status);
        Assert.Equal(categoryId, transaction.CategoryId);
    }

    [Fact]
    public async Task MovementsPage_FiltersByYear_AndShowsTotalsByCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var expenseCategory = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Mantenimiento");
        var incomeCategory = await LedgerTestHelper.SeedCategoryAsync(
            factory.Services, name: "Subvenciones", kind: LedgerCategoryKind.Income, sortOrder: 20);

        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -100m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "MANTENIMENT", categoryId: expenseCategory,
            bookingDate: new DateOnly(2027, 1, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -50m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "MANTENIMENT DOS", categoryId: expenseCategory,
            bookingDate: new DateOnly(2027, 2, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 200m, BankTransactionStatus.Categorized,
            movement: "TRANSFER", details: "SUBVENCIO", categoryId: incomeCategory,
            bookingDate: new DateOnly(2027, 3, 10));
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -999m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "MOVIMENT 2026", categoryId: expenseCategory,
            bookingDate: new DateOnly(2026, 5, 10));

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Ledger/Movements?year=2027");

        Assert.Contains("Mantenimiento", html, StringComparison.Ordinal);
        Assert.Contains("Subvenciones", html, StringComparison.Ordinal);
        Assert.Contains(Money(150m), html, StringComparison.Ordinal);
        Assert.Contains(Money(200m), html, StringComparison.Ordinal);
        Assert.Contains(Money(50m), html, StringComparison.Ordinal);
        Assert.DoesNotContain("MOVIMENT 2026", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MovementsPage_ChangeAndRemoveCategory()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var first = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var second = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Luz", sortOrder: 20);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, -40m, BankTransactionStatus.Categorized,
            movement: "REBUT", details: "FACTURA AIGUA", categoryId: first);

        var change = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Movements?handler=ChangeCategory",
            new Dictionary<string, string?>
            {
                ["transactionId"] = transactionId.ToString(),
                ["newCategoryId"] = second.ToString(),
                ["year"] = "2027",
            });
        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);
        Assert.Equal(
            second,
            (await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId)).CategoryId);

        var remove = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Movements?handler=RemoveCategory",
            new Dictionary<string, string?>
            {
                ["transactionId"] = transactionId.ToString(),
                ["year"] = "2027",
            });
        Assert.Equal(HttpStatusCode.Redirect, remove.StatusCode);

        var transaction = await LedgerTestHelper.LoadTransactionAsync(factory.Services, transactionId);
        Assert.Null(transaction.CategoryId);
        Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
    }

    [Fact]
    public async Task CategoriesPage_CreatesEditsToggles_AndRejectsDuplicateName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);

        var create = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Categories/Create",
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Seguros",
                ["Input.Kind"] = nameof(LedgerCategoryKind.Expense),
                ["Input.SortOrder"] = "10",
                ["Input.IsActive"] = "true",
            });
        Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);

        int categoryId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var category = await db.LedgerCategories.SingleAsync();
            categoryId = category.Id;
            Assert.Equal("Seguros", category.Name);
            Assert.True(category.IsActive);
        }

        var duplicate = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Categories/Create",
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Seguros",
                ["Input.Kind"] = nameof(LedgerCategoryKind.Expense),
                ["Input.SortOrder"] = "20",
                ["Input.IsActive"] = "true",
            });
        Assert.Contains(
            "Ya existe una categoría con ese nombre.",
            await MembersTestHelper.ReadHtmlAsync(duplicate),
            StringComparison.Ordinal);

        var edit = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Ledger/Categories/Edit?id={categoryId}",
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Seguros y asistencias",
                ["Input.SortOrder"] = "30",
                ["Input.IsActive"] = "false",
            },
            getUrl: $"/Ledger/Categories/Edit?id={categoryId}");
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);

        var edited = await LedgerTestHelper.LoadCategoryAsync(factory.Services, categoryId);
        Assert.Equal("Seguros y asistencias", edited.Name);
        Assert.Equal(30, edited.SortOrder);
        Assert.False(edited.IsActive);

        var toggle = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            $"/Ledger/Categories?handler=ToggleActive&id={categoryId}",
            new Dictionary<string, string?>());
        Assert.Equal(HttpStatusCode.Redirect, toggle.StatusCode);
        Assert.True((await LedgerTestHelper.LoadCategoryAsync(factory.Services, categoryId)).IsActive);
    }

    [Fact]
    public async Task RulesPage_ChangesCategoryAndDeletes()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var first = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Agua");
        var second = await LedgerTestHelper.SeedCategoryAsync(factory.Services, name: "Luz", sortOrder: 20);
        var ruleId = await SeedRuleAsync(factory.Services, first);

        var change = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Rules?handler=ChangeCategory",
            new Dictionary<string, string?>
            {
                ["id"] = ruleId.ToString(),
                ["categoryId"] = second.ToString(),
            });
        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(second, (await db.CategoryRules.SingleAsync()).CategoryId);
        }

        var delete = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Rules?handler=Delete",
            new Dictionary<string, string?> { ["id"] = ruleId.ToString() });
        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.CategoryRules.CountAsync());
        }
    }

    [Fact]
    public async Task ClassifyPage_PaginatesTwentyFiveOldestFirst()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        await LedgerTestHelper.SeedCategoryAsync(factory.Services);

        for (var i = 0; i < 30; i++)
        {
            await LedgerTestHelper.SeedTransactionAsync(
                factory.Services,
                -10m,
                movement: "REBUT",
                details: $"MOVIMENT {i:00}",
                bookingDate: new DateOnly(2027, 1, 1).AddDays(i));
        }

        var firstPage = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Ledger/Classify");
        Assert.Contains("MOVIMENT 00", firstPage, StringComparison.Ordinal);
        Assert.Contains("MOVIMENT 24", firstPage, StringComparison.Ordinal);
        Assert.DoesNotContain("MOVIMENT 25", firstPage, StringComparison.Ordinal);
        Assert.Contains("Página 1 de 2", firstPage, StringComparison.Ordinal);

        var secondPage = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Ledger/Classify?pageNumber=2");
        Assert.Contains("MOVIMENT 25", secondPage, StringComparison.Ordinal);
        Assert.DoesNotContain("MOVIMENT 00", secondPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Home_ShowsClassifyCard()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        await LedgerTestHelper.SeedTransactionAsync(factory.Services, -10m);
        await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 20m, BankTransactionStatus.NotAFee,
            movement: "TRANSFER", details: "DONATIU");

        var html = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");

        Assert.Contains("Gastos sin clasificar", html, StringComparison.Ordinal);
        Assert.Matches(new Regex("Gastos sin clasificar.*?>2<", RegexOptions.Singleline), html);
    }

    [Fact]
    public async Task Reconcile_NotAFeeStrip_LinksToClassify()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var treasurerId = await SeedAsync(factory.Services, AppRole.Treasurer);
        var transactionId = await LedgerTestHelper.SeedTransactionAsync(
            factory.Services, 25m, movement: "TRANSFER", details: "DONATIU");

        var response = await ReconcileTestHelper.PostHtmxFormAsync(
            client,
            treasurerId,
            "/Banking/Reconcile?handler=NotAFee",
            new List<KeyValuePair<string, string?>>
            {
                new("transactionId", transactionId.ToString()),
            });

        response.EnsureSuccessStatusCode();
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("Marcado como no cuota", html, StringComparison.Ordinal);
        Assert.Contains("/Ledger/Classify", html, StringComparison.Ordinal);
        Assert.Contains("Clasificar", html, StringComparison.Ordinal);
    }

    private static string Money(decimal value) =>
        value.ToString("N2", new System.Globalization.CultureInfo("es")) + " €";

    private static HttpClient NewClient(AsociaWebFactory factory) =>
        factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });

    private static async Task<int> SeedAsync(IServiceProvider services, AppRole role) =>
        await MembersTestHelper.SeedMemberAsync(
            services,
            email: role == AppRole.Treasurer ? "tresorera@example.org" : "secretaria@example.org",
            number: role == AppRole.Treasurer ? 1 : 2,
            roles: role);

    private static async Task<int> SeedRuleAsync(IServiceProvider services, int categoryId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var rule = new CategoryRule
        {
            CategoryId = categoryId,
            MovementKey = "REBUT",
            CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        db.CategoryRules.Add(rule);
        await db.SaveChangesAsync();
        return rule.Id;
    }

    private static async Task<int> FirstTransactionIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.Select(t => t.Id).FirstAsync();
    }
}
