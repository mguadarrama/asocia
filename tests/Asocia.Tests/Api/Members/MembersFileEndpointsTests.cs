using System.Net;
using System.Text;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Members;

// Exportaciones, CSV de ejemplo e importacion en dos pasos. El preview se
// queda en el servidor y la confirmacion usa el token que devuelve.
public sealed class MembersFileEndpointsTests
{
    private const string Header =
        "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn;Alias;CoHolderName;Notes";

    [Fact]
    public async Task Export_ReturnsCsvWithFilteredRegister()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        await MembersApi.AddLeftMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "socios.csv",
            response.Content.Headers.ContentDisposition?.FileName
                ?? response.Content.Headers.ContentDisposition?.FileNameStar
                ?? "");
        var csv = await response.Content.ReadAsStringAsync();
        var header = csv.Split('\n')[0].TrimEnd('\r');
        Assert.Equal(
            "MemberNumber;FirstName;LastName;Email;Phone;JoinedOn;Status", header);
        Assert.DoesNotContain("NationalId", csv);
        Assert.DoesNotContain("Alias", csv);
        Assert.DoesNotContain("Notes", csv);
        Assert.DoesNotContain("CoHolderName", csv);
        Assert.Contains(member.Email!, csv);
        // La exportacion por defecto es el registro activo: la baja no sale.
        Assert.Equal(2, csv.Split('\n').Count(line => line.Contains("@example.org")));
    }

    [Fact]
    public async Task Export_WithAll_ShowsTheStatusColumn()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        await MembersApi.AddMemberAsync(fixture);
        await MembersApi.AddLeftMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var csv = await client.GetStringAsync("/api/v1/members/export?status=all");

        Assert.Contains(";active", csv);
        Assert.Contains(";left", csv);
    }

    [Fact]
    public async Task ImportSample_ReturnsExampleCsv()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members/import-sample");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(
            "socios-ejemplo.csv",
            response.Content.Headers.ContentDisposition?.FileName
                ?? response.Content.Headers.ContentDisposition?.FileNameStar
                ?? "");
        var csv = await response.Content.ReadAsStringAsync();
        Assert.Contains("MemberNumber;FirstName", csv);
    }

    [Fact]
    public async Task Import_PreviewAndCommit_InsertsOnlyValidRows()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var email = MembersApi.Email("importada");
        var csv = Header + "\n"
            + $"5001;Júlia;Ferrer Casals;{email};600111222;00000001R;15/01/2027;;;"
            + "\n"
            + "5002;Pau;Vidal Rius;;; ;16/01/2027;;;";

        var preview = await MembersApi.PostFileAsync(
            client, "/api/v1/members/imports/preview", Encoding.UTF8.GetBytes(csv),
            "socios.csv", csrf);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var previewBody = await MembersApi.ReadJsonAsync(preview);
        Assert.Single(previewBody.RootElement.GetProperty("validRows").EnumerateArray());
        Assert.Single(previewBody.RootElement.GetProperty("errorRows").EnumerateArray());
        var token = previewBody.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(token));

        var commit = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/imports/{token}/commit", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
        using var commitBody = await MembersApi.ReadJsonAsync(commit);
        Assert.Equal(1, commitBody.RootElement.GetProperty("imported").GetInt32());
        Assert.Equal(1, commitBody.RootElement.GetProperty("skipped").GetInt32());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var imported = await db.Members.SingleAsync(m => m.Email == email);
        Assert.Equal(5001, imported.MemberNumber);
    }

    [Fact]
    public async Task Import_Windows1252Csv_KeepsAccentsThroughPreviewAndCommit()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var email = MembersApi.Email("windows");
        var csv = Header + "\n"
            + $"5010;Núria;Martí Peña;{email};600111222;00000001R;15/01/2027;;;";
        // Windows-1252: los acentos no son UTF-8 valido, asi que el lector
        // tiene que detectar la codificacion por el fallo del decodificador.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding(1252).GetBytes(csv);

        var preview = await MembersApi.PostFileAsync(
            client, "/api/v1/members/imports/preview", bytes, "socios.csv", csrf);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var previewBody = await MembersApi.ReadJsonAsync(preview);
        var validRow = Assert.Single(
            previewBody.RootElement.GetProperty("validRows").EnumerateArray());
        Assert.Equal("Núria", validRow.GetProperty("firstName").GetString());
        Assert.Equal("Martí Peña", validRow.GetProperty("lastName").GetString());
        var token = previewBody.RootElement.GetProperty("token").GetString();

        var commit = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/imports/{token}/commit", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
        using var commitBody = await MembersApi.ReadJsonAsync(commit);
        Assert.Equal(1, commitBody.RootElement.GetProperty("imported").GetInt32());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var imported = await db.Members.SingleAsync(m => m.Email == email);
        Assert.Equal("Núria", imported.FirstName);
        Assert.Equal("Martí Peña", imported.LastName);
    }

    [Fact]
    public async Task Import_PreviewReportsIgnoredOldColumns()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var csv = Header + ";BirthDate\n"
            + $"5003;Júlia;Ferrer Casals;{MembersApi.Email("antigua")};600111222;00000001R;15/01/2027;;;01/01/1990";

        var preview = await MembersApi.PostFileAsync(
            client, "/api/v1/members/imports/preview", Encoding.UTF8.GetBytes(csv),
            "socios.csv", csrf);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(preview);
        Assert.Contains(
            body.RootElement.GetProperty("ignoredColumns").EnumerateArray(),
            column => column.GetString() == "BirthDate");
    }

    [Fact]
    public async Task Import_PreviewWithoutCsrf_ReturnsCsrfInvalid()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, _) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var __ = client;
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(Header), "ignored");

        // Sin cabecera X-XSRF-TOKEN: el filtro del grupo rechaza el multipart.
        var response = await client.PostAsync("/api/v1/members/imports/preview", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("csrf.invalid", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Import_PreviewWithoutFile_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var form = new MultipartFormDataContent();
        // Un formulario multipart bien formado pero sin el campo "file".
        form.Add(new StringContent("x"), "ignored");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/members/imports/preview")
        {
            Content = form,
        };
        request.Headers.Add("X-XSRF-TOKEN", csrf);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("file")[0].GetString());
    }

    [Fact]
    public async Task Import_PreviewWithRequestOverLimit_Returns413AndDoesNotProcessIt()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);

        var form = new MultipartFormDataContent();
        var csv = $"{Header}\n1;Marta;Puig;socia@example.org;;;2027-01-10;;;";
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "socios.csv");
        form.Add(new StringContent(new string('x', 4 * 1024 * 1024)), "padding");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/members/imports/preview")
        {
            Content = form,
        };
        request.Headers.Add("X-XSRF-TOKEN", csrf);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("request.too_large", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Import_PreviewWithoutHeaders_ReturnsDomainCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var csv = "Foo;Bar\n1;2";

        var response = await MembersApi.PostFileAsync(
            client, "/api/v1/members/imports/preview", Encoding.UTF8.GetBytes(csv),
            "socios.csv", csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("members.invalid_headers", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Import_CommitWithUnknownToken_ReturnsImportExpired()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client, "/api/v1/members/imports/no-existe/commit", new { }, csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.import_expired", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Import_TooLongNotesAndAlias_ReportTooLongInPreview()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var csv = Header + "\n"
            + $"5011;Júlia;Ferrer Casals;{MembersApi.Email("largos")};600111222;00000001R;"
            + $"15/01/2027;{new string('a', 101)};;{new string('n', 2001)}";

        var preview = await MembersApi.PostFileAsync(
            client, "/api/v1/members/imports/preview", Encoding.UTF8.GetBytes(csv),
            "socios.csv", csrf);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(preview);
        var errorRow = Assert.Single(body.RootElement.GetProperty("errorRows").EnumerateArray());
        var errors = errorRow.GetProperty("errors").EnumerateArray().ToList();
        Assert.Contains(errors, violation =>
            violation.GetProperty("field").GetString() == "alias"
            && violation.GetProperty("code").GetString() == "too_long");
        Assert.Contains(errors, violation =>
            violation.GetProperty("field").GetString() == "notes"
            && violation.GetProperty("code").GetString() == "too_long");

        var token = body.RootElement.GetProperty("token").GetString();
        var commit = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/imports/{token}/commit", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, commit.StatusCode);
        using var commitBody = await MembersApi.ReadJsonAsync(commit);
        Assert.Equal(0, commitBody.RootElement.GetProperty("imported").GetInt32());
        Assert.Equal(1, commitBody.RootElement.GetProperty("skipped").GetInt32());
    }

    [Fact]
    public async Task Import_PreviewOfDuplicateEmail_ReportsCodeInRow()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var existing = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var csv = Header + "\n"
            + $"5004;Júlia;Ferrer Casals;{existing.Email};600111222;00000001R;15/01/2027;;;";

        var preview = await MembersApi.PostFileAsync(
            client, "/api/v1/members/imports/preview", Encoding.UTF8.GetBytes(csv),
            "socios.csv", csrf);

        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(preview);
        var error = body.RootElement.GetProperty("errorRows")[0];
        Assert.Contains(
            error.GetProperty("errors").EnumerateArray(),
            violation => violation.GetProperty("field").GetString() == "email"
                && violation.GetProperty("code").GetString() == "email_taken");
    }
}
