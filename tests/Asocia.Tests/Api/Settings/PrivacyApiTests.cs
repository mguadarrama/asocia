using System.Net;
using System.Text.Json;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Settings;

// API de Ajustes → Privacidad: aviso propio, candidatos del plazo de
// conservación y anonimización con confirmación escrita. Solo Admin.
public sealed class PrivacyApiTests
{
    private static async Task ConfigureRetentionAsync(
        ApiFixture fixture, HttpClient client, int years = 1)
    {
        var csrf = await GetCsrfAsync(client);
        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/settings",
            ValidSettings(anonymizeAfterYears: years),
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<Member> AddExMemberAsync(
        ApiFixture fixture, DateOnly leftOn)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(email: $"exsocia-{Guid.NewGuid():N}@example.org");
        member.LeftOn = leftOn;
        member.LeaveReason = LeaveReason.Voluntary;
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member;
    }

    [Fact]
    public async Task Get_AsAdmin_ReturnsRetentionNoticeAndCandidates()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        await ConfigureRetentionAsync(fixture, client);
        var exMember = await AddExMemberAsync(fixture, new DateOnly(2025, 1, 10));

        var response = await client.GetAsync("/api/v1/privacy");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(1, body.RootElement.GetProperty("anonymizeAfterYears").GetInt32());
        Assert.True(body.RootElement.GetProperty("retentionConfigured").GetBoolean());
        var candidates = body.RootElement.GetProperty("candidates").EnumerateArray().ToList();
        var candidate = Assert.Single(candidates);
        Assert.Equal(exMember.Id, candidate.GetProperty("memberId").GetInt32());
        Assert.Equal("2025-01-10", candidate.GetProperty("leftOn").GetString());
        Assert.False(candidate.GetProperty("hasPendingCharges").GetBoolean());
    }

    [Fact]
    public async Task Get_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/privacy");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: AppRole.Secretary);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/privacy");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetCandidateCount_WithoutRetention_ReturnsNull()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/privacy/candidate-count");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("count").ValueKind);
    }

    [Fact]
    public async Task GetCandidateCount_WithRetention_CountsCandidates()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        await ConfigureRetentionAsync(fixture, client);
        await AddExMemberAsync(fixture, new DateOnly(2025, 1, 10));

        var response = await client.GetAsync("/api/v1/privacy/candidate-count");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(1, body.RootElement.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task GetCandidateCount_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/privacy/candidate-count");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetCandidateCount_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/privacy/candidate-count");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SaveNotice_AsAdmin_StoresIt()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/privacy/notice",
            new { privacyNotice = "Aviso inventado para los tests." },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(
            "Aviso inventado para los tests.",
            (await db.AssociationSettings.FindAsync(1))?.PrivacyNotice);

        var get = await client.GetAsync("/api/v1/privacy");
        using var body = await ReadJsonAsync(get);
        Assert.Equal(
            "Aviso inventado para los tests.",
            body.RootElement.GetProperty("privacyNotice").GetString());
    }

    [Fact]
    public async Task SaveNotice_TooLong_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/privacy/notice",
            new { privacyNotice = new string('a', 20001) },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("max_length", FirstError(problem, "privacyNotice"));
    }

    [Fact]
    public async Task SaveNotice_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Put,
            "/api/v1/privacy/notice",
            new { privacyNotice = "Aviso" },
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SaveNotice_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/privacy/notice",
            new { privacyNotice = "Aviso" },
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Anonymize_WithCorrectNumber_AnonymizesTheExMember()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        await ConfigureRetentionAsync(fixture, client);
        var exMember = await AddExMemberAsync(fixture, new DateOnly(2025, 1, 10));
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/privacy/candidates/{exMember.Id}/anonymize",
            new { confirmation = exMember.MemberNumber?.ToString() },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(1, body.RootElement.GetProperty("anonymized").GetInt32());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.Members.FindAsync(exMember.Id);
        Assert.NotNull(stored?.AnonymizedAtUtc);
        Assert.NotEqual(exMember.Email, stored!.Email);
        Assert.Equal(MemberAnonymization.AnonymizedFirstName, stored.FirstName);
    }

    [Fact]
    public async Task Anonymize_WrongNumber_ReturnsConfirmationMismatch()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        await ConfigureRetentionAsync(fixture, client);
        var exMember = await AddExMemberAsync(fixture, new DateOnly(2025, 1, 10));
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/privacy/candidates/{exMember.Id}/anonymize",
            new { confirmation = "999999" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "settings.confirmation_mismatch",
            problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            exMember.MemberNumber?.ToString(),
            problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Anonymize_UnknownMember_Returns404()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/privacy/candidates/99999/anonymize",
            new { confirmation = "1" },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.member_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Anonymize_ExMemberStillActive_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);
        var active = await fixture.AddMemberAsync(email: "activa@example.org");

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/privacy/candidates/{active.Id}/anonymize",
            new { confirmation = active.MemberNumber?.ToString() },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.member_not_left", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Anonymize_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Post,
            "/api/v1/privacy/candidates/1/anonymize",
            new { confirmation = "1" },
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymize_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/privacy/candidates/1/anonymize",
            new { confirmation = "1" },
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task AnonymizeAll_WithCorrectCount_AnonymizesEveryCandidate()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        await ConfigureRetentionAsync(fixture, client);
        await AddExMemberAsync(fixture, new DateOnly(2025, 1, 10));
        await AddExMemberAsync(fixture, new DateOnly(2024, 5, 20));
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/privacy/anonymize-all",
            new { confirmation = "2" },
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(2, body.RootElement.GetProperty("anonymized").GetInt32());

        var get = await client.GetAsync("/api/v1/privacy");
        using var after = await ReadJsonAsync(get);
        Assert.Empty(after.RootElement.GetProperty("candidates").EnumerateArray());
    }

    [Fact]
    public async Task AnonymizeAll_WrongCount_ReturnsConfirmationMismatch()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        await ConfigureRetentionAsync(fixture, client);
        await AddExMemberAsync(fixture, new DateOnly(2025, 1, 10));
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/privacy/anonymize-all",
            new { confirmation = "5" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "settings.confirmation_mismatch",
            problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("1", problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task AnonymizeAll_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Post,
            "/api/v1/privacy/anonymize-all",
            new { confirmation = "0" },
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnonymizeAll_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/privacy/anonymize-all",
            new { confirmation = "0" },
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
