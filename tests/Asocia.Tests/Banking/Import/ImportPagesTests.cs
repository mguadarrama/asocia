using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Banking.Import;

// Paginas de Banking: subida del extracto, listas, permisos y textos.
public sealed class ImportPagesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task UploadSample_ShowsNewCount_AndMovementsAppearInList()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("15 nuevos, 0 duplicados", html, StringComparison.Ordinal);

        var accountId = await SingleAccountIdAsync(factory.Services);
        var list = await SendAsync(client, HttpMethod.Get, $"/Banking?accountId={accountId}", treasurerId);
        list.EnsureSuccessStatusCode();
        var listHtml = await list.Content.ReadAsStringAsync();
        Assert.Contains("QUOTA 2027 SOCI 112", listHtml, StringComparison.Ordinal);
        Assert.Contains("amount-negative", listHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadWithFromDate_ShowsSkippedMessage_AndHistoryShowsSkipped()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(
            client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"),
            fromDate: new DateOnly(2027, 2, 1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("10 nuevos, 0 duplicados", html, StringComparison.Ordinal);
        Assert.Contains("5 movimientos anteriores al", html, StringComparison.Ordinal);
        Assert.Equal(10, await CountTransactionsAsync(factory.Services));

        var imports = await SendAsync(client, HttpMethod.Get, "/Banking/Imports", treasurerId);
        imports.EnsureSuccessStatusCode();
        var importsHtml = await imports.Content.ReadAsStringAsync();
        Assert.Contains("Omitidos", importsHtml, StringComparison.Ordinal);
        Assert.Contains(">5<", importsHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadWithFromAndToDate_ShowsBothSkippedMessages_AndHistoryShowsBothCounters()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(
            client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"),
            fromDate: new DateOnly(2027, 2, 1),
            toDate: new DateOnly(2027, 2, 15));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("5 nuevos, 0 duplicados", html, StringComparison.Ordinal);
        Assert.Contains("5 movimientos anteriores al", html, StringComparison.Ordinal);
        Assert.Contains("5 movimientos posteriores al", html, StringComparison.Ordinal);
        Assert.Contains("Importar solo movimientos hasta", html, StringComparison.Ordinal);
        Assert.Equal(5, await CountTransactionsAsync(factory.Services));

        var imports = await SendAsync(client, HttpMethod.Get, "/Banking/Imports", treasurerId);
        imports.EnsureSuccessStatusCode();
        var importsHtml = WebUtility.HtmlDecode(await imports.Content.ReadAsStringAsync());
        Assert.Contains("Omitidos (anteriores)", importsHtml, StringComparison.Ordinal);
        Assert.Contains("Omitidos (posteriores)", importsHtml, StringComparison.Ordinal);
        Assert.Contains(">5<", importsHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadWithFromAfterTo_ShowsTranslatedError_AndImportsNothing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(
            client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"),
            fromDate: new DateOnly(2027, 2, 20),
            toDate: new DateOnly(2027, 2, 1));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("no puede ser posterior a la fecha", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountTransactionsAsync(factory.Services));
        Assert.Equal(0, await CountImportsAsync(factory.Services));
    }

    [Fact]
    public async Task UploadWithFromAfterTo_InCatalan_ShowsTranslatedError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(
            client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"),
            culture: "ca",
            fromDate: new DateOnly(2027, 2, 20),
            toDate: new DateOnly(2027, 2, 1));

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("no pot ser posterior a la data", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountTransactionsAsync(factory.Services));
    }

    [Fact]
    public async Task UploadSameFileTwice_ShowsAlreadyImported()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));
        var second = await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));

        var html = WebUtility.HtmlDecode(await second.Content.ReadAsStringAsync());
        Assert.Contains("ya se importó", html, StringComparison.Ordinal);
        Assert.Equal(15, await CountTransactionsAsync(factory.Services));
    }

    [Fact]
    public async Task UploadNonStatement_ShowsTranslatedError_AndCreatesNothing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "notas.xls", "hello"u8.ToArray());

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("formato no reconocido", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountTransactionsAsync(factory.Services));
        Assert.Equal(0, await CountImportsAsync(factory.Services));
    }

    [Fact]
    public async Task UploadNonStatement_InCatalan_ShowsTranslatedError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "notas.xls", "hello"u8.ToArray(), culture: "ca");

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("format no reconegut", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadTooBigFile_ShowsError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", new byte[5 * 1024 * 1024 + 1]);

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("no puede superar los 5 MB", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountImportsAsync(factory.Services));
    }

    // Punto 6 de la revisión: un cuerpo de 7 MB supera el tope de negocio
    // pero entra en los límites del servidor, así que llega al handler y
    // muestra el error traducido (no una página 413 en blanco).
    [Fact]
    public async Task UploadSevenMegabytes_ShowsTranslatedTooBigError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", new byte[7 * 1024 * 1024]);

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("no puede superar los 5 MB", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountImportsAsync(factory.Services));
        Assert.Equal(0, await CountTransactionsAsync(factory.Services));
    }

    [Fact]
    public async Task UploadBadExtension_ShowsError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "notas.txt", "hello"u8.ToArray());

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(".xls, .xlsx o .csv", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountImportsAsync(factory.Services));
    }

    [Fact]
    public async Task RowError_ShowsTranslatedRowMessage()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostStatementAsync(client, "/Banking/Import", treasurerId, "trencat.xls", FixtureBytes("caixabank-sample-badrow.xls"));

        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Fila 5: fecha no válida", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountImportsAsync(factory.Services));
        Assert.Equal(0, await CountTransactionsAsync(factory.Services));
    }

    [Theory]
    [InlineData("/Banking")]
    [InlineData("/Banking/Import")]
    [InlineData("/Banking/Imports")]
    [InlineData("/Banking/Accounts")]
    public async Task SecretaryWithoutTreasuryRole_GetsForbidden(string url)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var secretaryId = await AddMemberAsync(factory.Services, AppRole.Secretary);

        var response = await SendAsync(client, HttpMethod.Get, url, secretaryId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Iban_IsMaskedInLists_AndFullOnlyInDetails()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));
        var accountId = await SingleAccountIdAsync(factory.Services);

        var list = await SendAsync(client, HttpMethod.Get, "/Banking/Accounts", treasurerId);
        var listHtml = WebUtility.HtmlDecode(await list.Content.ReadAsStringAsync());
        Assert.Contains("ES•• •••• … 0000", listHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("ES0000000000000000000000", listHtml, StringComparison.Ordinal);

        var details = await SendAsync(client, HttpMethod.Get, $"/Banking/Account?id={accountId}", treasurerId);
        var detailsHtml = await details.Content.ReadAsStringAsync();
        Assert.Contains("ES0000000000000000000000", detailsHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameAccount_ChangesDisplayName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));
        var accountId = await SingleAccountIdAsync(factory.Services);

        var response = await PostFormAsync(
            client,
            $"/Banking/Accounts?handler=Rename",
            treasurerId,
            new Dictionary<string, string>
            {
                ["id"] = accountId.ToString(),
                ["displayName"] = "Cuenta corriente",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var list = await SendAsync(client, HttpMethod.Get, "/Banking/Accounts", treasurerId);
        Assert.Contains("Cuenta corriente", await list.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportsHistory_ShowsFileAndTotals()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));

        var response = await SendAsync(client, HttpMethod.Get, "/Banking/Imports", treasurerId);

        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("moviments.xls", html, StringComparison.Ordinal);
        Assert.Contains("15", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Filters_KindAndSearch_NarrowTheList()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        await PostStatementAsync(client, "/Banking/Import", treasurerId, "moviments.xls", FixtureBytes("caixabank-sample.xls"));
        var accountId = await SingleAccountIdAsync(factory.Services);

        var income = await SendAsync(client, HttpMethod.Get, $"/Banking?accountId={accountId}&kind=income", treasurerId);
        var incomeHtml = await income.Content.ReadAsStringAsync();
        Assert.Contains("QUOTA 2027 SOCI 112", incomeHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("FACTURA AIGUA", incomeHtml, StringComparison.Ordinal);

        var search = await SendAsync(client, HttpMethod.Get, $"/Banking?accountId={accountId}&q=LLUM", treasurerId);
        var searchHtml = await search.Content.ReadAsStringAsync();
        Assert.Contains("LLUM", searchHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("MANTENIMENT", searchHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BankMenuItem_VisibleToTreasurer_HiddenFromMember()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        var memberId = await AddMemberAsync(factory.Services);

        var treasurerHome = await SendAsync(client, HttpMethod.Get, "/Index", treasurerId);
        Assert.Contains("/Banking", await treasurerHome.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var memberHome = await SendAsync(client, HttpMethod.Get, "/Index", memberId);
        Assert.DoesNotContain("/Banking", await memberHome.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportPage_WithCatalanCookie_ShowsCatalanTexts()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var request = new HttpRequestMessage(HttpMethod.Get, "/Banking/Import");
        request.Headers.Add(TestAuth.MemberHeader, treasurerId.ToString());
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Importar extracte", html, StringComparison.Ordinal);
    }

    private static byte[] FixtureBytes(string name) => File.ReadAllBytes(FixturePath(name));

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
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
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

    private static async Task<int> SingleAccountIdAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankAccounts.Select(a => a.Id).SingleAsync();
    }

    private static async Task<int> CountTransactionsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankTransactions.CountAsync();
    }

    private static async Task<int> CountImportsAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.BankStatementImports.CountAsync();
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, int memberId)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostStatementAsync(
        HttpClient client,
        string url,
        int memberId,
        string fileName,
        byte[] bytes,
        string? culture = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null)
    {
        var getRequest = new HttpRequestMessage(HttpMethod.Get, url);
        getRequest.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        if (culture is not null)
        {
            getRequest.Headers.Add("Cookie", $".AspNetCore.Culture=c={culture}|uic={culture}");
        }

        var get = await client.SendAsync(getRequest);
        get.EnsureSuccessStatusCode();
        var token = ExtractAntiforgeryToken(await get.Content.ReadAsStringAsync());

        var content = new MultipartFormDataContent();
        content.Add(new StringContent(token), "__RequestVerificationToken");
        if (fromDate.HasValue)
        {
            content.Add(new StringContent(fromDate.Value.ToString("yyyy-MM-dd")), "FromDate");
        }

        if (toDate.HasValue)
        {
            content.Add(new StringContent(toDate.Value.ToString("yyyy-MM-dd")), "ToDate");
        }
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.ms-excel");
        content.Add(file, "Upload", fileName);

        var post = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        post.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        if (culture is not null)
        {
            post.Headers.Add("Cookie", $".AspNetCore.Culture=c={culture}|uic={culture}");
        }

        return await client.SendAsync(post);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        string url,
        int memberId,
        Dictionary<string, string> form)
    {
        var get = await SendAsync(client, HttpMethod.Get, GetUrl(url), memberId);
        get.EnsureSuccessStatusCode();
        var token = ExtractAntiforgeryToken(await get.Content.ReadAsStringAsync());

        form["__RequestVerificationToken"] = token;
        var post = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(form),
        };
        post.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return await client.SendAsync(post);
    }

    private static string GetUrl(string url)
    {
        var query = url.IndexOf('?');
        return query < 0 ? url : url[..query];
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var input = Regex.Match(html, @"<input[^>]*name=""__RequestVerificationToken""[^>]*>");
        Assert.True(input.Success, "La página no trae token antifalsificación.");
        var value = Regex.Match(input.Value, @"value=""([^""]+)""");
        Assert.True(value.Success, "El token antifalsificación no tiene valor.");
        return value.Groups[1].Value;
    }
}
