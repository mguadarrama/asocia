using System.Net;
using System.Text;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Banking;

// Endpoints de /api/v1/bank-statements: historial e importación multipart.
// Los .xls son los inventados de tests/Asocia.Tests/Fixtures/Banking.
public sealed class BankStatementsApiTests
{
    [Fact]
    public async Task List_ReturnsTheImportHistory()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        await BankingApiHelper.SeedImportAsync(
            fixture, account.Id, importedByMemberId: treasurer.Id, fileName: "extracto-inventado.xls");
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await BankingApiHelper.GetAsync(client, "/api/v1/bank-statements");

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        var items = body.RootElement.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal("extracto-inventado.xls", items[0].GetProperty("fileName").GetString());
        Assert.Equal("Marta Puig Soler", items[0].GetProperty("importedBy").GetString());
        Assert.Equal("Cuenta principal", items[0].GetProperty("account").GetString());
        Assert.Equal(2, items[0].GetProperty("totalRows").GetInt32());
    }

    [Fact]
    public async Task Import_UploadsTheSampleStatement()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        await using var file = File.OpenRead(BankingApiHelper.FixturePath("caixabank-sample.xls"));
        var response = await BankingApiHelper.PostMultipartAsync(
            client,
            "/api/v1/bank-statements",
            file,
            "moviments.xls",
            [],
            csrf);

        using var body = await BankingApiHelper.ReadJsonAsync(response);
        Assert.Equal("Imported", body.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(15, body.RootElement.GetProperty("newRows").GetInt32());
        Assert.Equal(0, body.RootElement.GetProperty("duplicateRows").GetInt32());
        Assert.Equal("2027-01-10", body.RootElement.GetProperty("firstBookingDate").GetString());
        Assert.Equal("2027-02-28", body.RootElement.GetProperty("lastBookingDate").GetString());
        Assert.Equal("0000", body.RootElement.GetProperty("account").GetProperty("displayName").GetString());
        Assert.False(body.RootElement.GetProperty("importedAtUtc").ValueKind == System.Text.Json.JsonValueKind.Null);

        // El historial ya tiene la importación hecha por la tesorera.
        var list = await BankingApiHelper.GetAsync(client, "/api/v1/bank-statements");
        using var listBody = await BankingApiHelper.ReadJsonAsync(list);
        var item = listBody.RootElement.GetProperty("items")[0];
        Assert.Equal("moviments.xls", item.GetProperty("fileName").GetString());
        Assert.Equal("Marta Puig Soler", item.GetProperty("importedBy").GetString());
    }

    [Fact]
    public async Task Import_SameFileAgain_ReturnsAlreadyImported()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);
        var path = BankingApiHelper.FixturePath("caixabank-sample.xls");

        await using (var first = File.OpenRead(path))
        {
            var response = await BankingApiHelper.PostMultipartAsync(
                client, "/api/v1/bank-statements", first, "moviments.xls", [], csrf);
            response.EnsureSuccessStatusCode();
        }

        await using var second = File.OpenRead(path);
        var repeated = await BankingApiHelper.PostMultipartAsync(
            client, "/api/v1/bank-statements", second, "moviments.xls", [], csrf);

        using var body = await BankingApiHelper.ReadJsonAsync(repeated);
        Assert.Equal("AlreadyImported", body.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(15, body.RootElement.GetProperty("newRows").GetInt32());
    }

    [Fact]
    public async Task Import_WithoutFile_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        await using var file = new MemoryStream();
        var response = await BankingApiHelper.PostMultipartAsync(
            client, "/api/v1/bank-statements", file, "vacio.xls", [], csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("file")[0].GetString());
    }

    [Fact]
    public async Task Import_WithRequestOverEightMiB_Returns413AndDoesNotImport()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        var account = await BankingApiHelper.SeedAccountAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        // El fichero es pequeño y válido; lo que pasa de 8 MiB es otra parte
        // del formulario. La petición se rechaza antes de leer el fichero.
        await using var file = File.OpenRead(BankingApiHelper.FixturePath("caixabank-sample.xls"));
        var response = await BankingApiHelper.PostMultipartAsync(
            client,
            "/api/v1/bank-statements",
            file,
            "moviments.xls",
            [
                new("accountId", account.Id.ToString()),
                new("padding", new string('x', 9 * 1024 * 1024)),
            ],
            csrf);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("request.too_large", problem.RootElement.GetProperty("code").GetString());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(0, await db.BankStatementImports.CountAsync());
    }

    [Fact]
    public async Task Import_WithBadExtension_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        await using var file = new MemoryStream(Encoding.UTF8.GetBytes("contenido inventado"));
        var response = await BankingApiHelper.PostMultipartAsync(
            client, "/api/v1/bank-statements", file, "extracto.pdf", [], csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "bad_extension",
            problem.RootElement.GetProperty("errors").GetProperty("file")[0].GetString());
    }

    [Fact]
    public async Task Import_WithUnrecognizedContent_ReturnsStatementNotRecognized()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        await using var file = new MemoryStream(Encoding.UTF8.GetBytes("contenido inventado"));
        var response = await BankingApiHelper.PostMultipartAsync(
            client, "/api/v1/bank-statements", file, "extracto-inventado.xls", [], csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "banking.statement_not_recognized",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Import_WithReversedDateRange_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        await using var file = File.OpenRead(BankingApiHelper.FixturePath("caixabank-sample.xls"));
        var response = await BankingApiHelper.PostMultipartAsync(
            client,
            "/api/v1/bank-statements",
            file,
            "moviments.xls",
            [
                new("fromDate", "2027-02-01"),
                new("toDate", "2027-01-01"),
            ],
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "before_from",
            problem.RootElement.GetProperty("errors").GetProperty("toDate")[0].GetString());
    }

    [Fact]
    public async Task Import_WithInvalidDate_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await BankingApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await BankingApiHelper.GetCsrfAsync(client);

        await using var file = File.OpenRead(BankingApiHelper.FixturePath("caixabank-sample.xls"));
        var response = await BankingApiHelper.PostMultipartAsync(
            client,
            "/api/v1/bank-statements",
            file,
            "moviments.xls",
            [new("fromDate", "01/02/2027")],
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "invalid_date",
            problem.RootElement.GetProperty("errors").GetProperty("fromDate")[0].GetString());
    }
}
