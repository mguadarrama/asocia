using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Api.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Documents;

// /api/v1/documents: leer y descargar con TreasuryRead; subir, vincular,
// desvincular y borrar con Treasury. La descarga lleva Content-Disposition,
// nosniff y una CSP que no deja ejecutar nada. Datos inventados.
public sealed class SupportingDocumentApiTests
{
    private static readonly byte[] PdfBytes =
        [.. Encoding.ASCII.GetBytes("%PDF-1.7\n"), .. new byte[64]];

    [Fact]
    public async Task UploadPdf_Returns201AndDownloadUsesSafeHeaders()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var uploaded = await UploadAsync(
            client, csrf, "factura de luz.pdf", PdfBytes, "application/pdf", amount: "42.50");

        Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(uploaded);
        var id = json.RootElement.GetProperty("id").GetInt32();
        Assert.Equal("factura de luz.pdf", json.RootElement.GetProperty("originalFileName").GetString());
        Assert.Equal("application/pdf", json.RootElement.GetProperty("contentType").GetString());
        Assert.Equal("Pending", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(42.50m, json.RootElement.GetProperty("amount").GetDecimal());
        Assert.Equal("2027-03-10", json.RootElement.GetProperty("date").GetString());

        var download = await LedgerApiHelper.GetAsync(client, $"/api/v1/documents/{id}/file");

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("factura de luz.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains(
            "default-src 'none'",
            download.Headers.GetValues("Content-Security-Policy").Single(),
            StringComparison.Ordinal);
        Assert.Equal(PdfBytes, await download.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Upload_HtmlDisguisedAsPdf_Returns400WithCode()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var bytes = Encoding.ASCII.GetBytes("<html><script>alert(1)</script></html>");
        var response = await UploadAsync(
            client, csrf, "factura.pdf", bytes, "application/pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("documents.unsupported_type", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Upload_TooLarge_ReturnsValidationError()
    {
        using var fixture = new ApiFixture(
            configureBuilder: builder =>
                builder.UseSetting("Asocia:SupportingDocuments:MaxBytes", "10"));
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var response = await UploadAsync(
            client, csrf, "factura.pdf", PdfBytes, "application/pdf");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", LedgerApiHelper.Code(problem));
        var errors = problem.RootElement.GetProperty("errors");
        Assert.Equal("too_large", errors.GetProperty("file")[0].GetString());
    }

    [Fact]
    public async Task SecretaryCanReadButNotUpload()
    {
        using var fixture = new ApiFixture();
        var secretary = await LedgerApiHelper.AddSecretaryAsync(fixture);
        var member = await fixture.AddMemberAsync(email: "socia-lectora@example.org");
        using var secretaryClient = fixture.AuthenticatedClient(secretary.Id);
        using var memberClient = fixture.AuthenticatedClient(member.Id);

        var list = await LedgerApiHelper.GetAsync(secretaryClient, "/api/v1/documents/pending");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        var forbiddenRead = await LedgerApiHelper.GetAsync(memberClient, "/api/v1/documents/pending");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRead.StatusCode);
        using var readProblem = await ApiFixture.ReadProblemAsync(forbiddenRead);
        Assert.Equal("auth.forbidden", LedgerApiHelper.Code(readProblem));

        var csrf = await LedgerApiHelper.GetCsrfAsync(secretaryClient);
        var upload = await UploadAsync(
            secretaryClient, csrf, "factura.pdf", PdfBytes, "application/pdf");
        Assert.Equal(HttpStatusCode.Forbidden, upload.StatusCode);
    }

    [Fact]
    public async Task WithoutSession_DocumentsEndpointsReturn401()
    {
        using var fixture = new ApiFixture();
        using var client = fixture.NewClient();

        var list = await LedgerApiHelper.GetAsync(client, "/api/v1/documents/pending");
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);

        var upload = await UploadAsync(client, csrf: null, "factura.pdf", PdfBytes, "application/pdf");
        Assert.Equal(HttpStatusCode.Unauthorized, upload.StatusCode);
    }

    [Fact]
    public async Task Links_MoveTheDocumentAndNeverSetBothTargets()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture, amount: -42.50m, bookingDate: new DateOnly(2027, 3, 10));
        var account = await LedgerApiHelper.SeedCashAccountAsync(fixture);
        var cashEntry = await LedgerApiHelper.SeedCashEntryAsync(
            fixture, account.Id, amount: -42.50m, date: new DateOnly(2027, 3, 10));
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var upload = await UploadAsync(
            client, csrf, "factura.pdf", PdfBytes, "application/pdf", amount: "42.50");
        using var uploaded = await LedgerApiHelper.ReadJsonAsync(upload);
        var id = uploaded.RootElement.GetProperty("id").GetInt32();

        var toBank = await LedgerApiHelper.PostAsync(
            client,
            $"/api/v1/documents/{id}/bank-transaction",
            new { bankTransactionId = transaction.Id },
            csrf);
        Assert.Equal(HttpStatusCode.OK, toBank.StatusCode);
        using var bankJson = await LedgerApiHelper.ReadJsonAsync(toBank);
        Assert.Equal(transaction.Id, bankJson.RootElement.GetProperty("bankTransactionId").GetInt32());
        Assert.Equal("Linked", bankJson.RootElement.GetProperty("status").GetString());

        var toCash = await LedgerApiHelper.PostAsync(
            client,
            $"/api/v1/documents/{id}/cash-entry",
            new { cashEntryId = cashEntry.Id },
            csrf);
        Assert.Equal(HttpStatusCode.OK, toCash.StatusCode);
        using var cashJson = await LedgerApiHelper.ReadJsonAsync(toCash);
        Assert.Equal(cashEntry.Id, cashJson.RootElement.GetProperty("cashEntryId").GetInt32());
        Assert.False(cashJson.RootElement.TryGetProperty("bankTransactionId", out var bankValue)
            && bankValue.ValueKind != System.Text.Json.JsonValueKind.Null);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.SupportingDocuments.SingleAsync();
        Assert.Null(stored.BankTransactionId);
        Assert.Equal(cashEntry.Id, stored.CashEntryId);

        var listed = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/documents?cashEntryId={cashEntry.Id}");
        using var listedJson = await LedgerApiHelper.ReadJsonAsync(listed);
        Assert.Single(listedJson.RootElement.GetProperty("items").EnumerateArray());

        var unlink = await LedgerApiHelper.PostAsync(
            client, $"/api/v1/documents/{id}/unlink", body: null, csrf);
        Assert.Equal(HttpStatusCode.OK, unlink.StatusCode);
        using var unlinked = await LedgerApiHelper.ReadJsonAsync(unlink);
        Assert.Equal("Pending", unlinked.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task LinkToUnknownTarget_Returns404()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var upload = await UploadAsync(client, csrf, "factura.pdf", PdfBytes, "application/pdf");
        using var uploaded = await LedgerApiHelper.ReadJsonAsync(upload);
        var id = uploaded.RootElement.GetProperty("id").GetInt32();

        var response = await LedgerApiHelper.PostAsync(
            client,
            $"/api/v1/documents/{id}/bank-transaction",
            new { bankTransactionId = 9999 },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("documents.target_not_found", LedgerApiHelper.Code(problem));
    }

    [Fact]
    public async Task Proposals_ReturnMatchingMovements()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        var transaction = await LedgerApiHelper.SeedTransactionAsync(
            fixture, amount: -42.50m, bookingDate: new DateOnly(2027, 3, 12));
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var upload = await UploadAsync(
            client, csrf, "factura.pdf", PdfBytes, "application/pdf", amount: "42.50");
        using var uploaded = await LedgerApiHelper.ReadJsonAsync(upload);
        var id = uploaded.RootElement.GetProperty("id").GetInt32();

        var response = await LedgerApiHelper.GetAsync(
            client, $"/api/v1/documents/{id}/proposals");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await LedgerApiHelper.ReadJsonAsync(response);
        var proposal = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("BankTransaction", proposal.GetProperty("kind").GetString());
        Assert.Equal(transaction.Id, proposal.GetProperty("id").GetInt32());
        Assert.Equal(-42.50m, proposal.GetProperty("amount").GetDecimal());
        Assert.False(proposal.GetProperty("hasSupportingDocuments").GetBoolean());
    }

    [Fact]
    public async Task Delete_RemovesRowAndFile()
    {
        using var fixture = new ApiFixture();
        var treasurer = await LedgerApiHelper.AddTreasurerAsync(fixture);
        using var client = fixture.AuthenticatedClient(treasurer.Id);
        var csrf = await LedgerApiHelper.GetCsrfAsync(client);

        var upload = await UploadAsync(client, csrf, "factura.pdf", PdfBytes, "application/pdf");
        using var uploaded = await LedgerApiHelper.ReadJsonAsync(upload);
        var id = uploaded.RootElement.GetProperty("id").GetInt32();

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.SupportingDocuments.SingleAsync();
        var path = Path.Combine(
            fixture.DataPath, "uploads", "documents", stored.StoredFileName);
        Assert.True(File.Exists(path));

        var response = await LedgerApiHelper.DeleteAsync(client, $"/api/v1/documents/{id}", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(File.Exists(path));
        using var check = fixture.Services.CreateScope();
        var checkDb = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.False(await checkDb.SupportingDocuments.AnyAsync());

        var missing = await LedgerApiHelper.GetAsync(client, $"/api/v1/documents/{id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client,
        string? csrf,
        string fileName,
        byte[] bytes,
        string contentType,
        string? amount = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        if (amount is not null)
        {
            form.Add(new StringContent(amount), "amount");
        }

        form.Add(new StringContent("2027-03-10"), "date");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/documents")
        {
            Content = form,
        };
        if (csrf is not null)
        {
            request.Headers.Add("X-XSRF-TOKEN", csrf);
        }

        return await client.SendAsync(request);
    }
}
