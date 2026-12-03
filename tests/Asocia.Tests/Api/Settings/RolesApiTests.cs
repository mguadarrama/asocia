using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Settings;

// API de Ajustes → Roles: socios con cargos y cuentas técnicas. Misma
// política Admin que la página y las mismas reglas de los servicios.
public sealed class RolesApiTests
{
    [Fact]
    public async Task Get_AsAdmin_ReturnsRoleHoldersAndSystemAccounts()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var treasurer = await fixture.AddMemberAsync(
            email: "tesorera@example.org", role: AppRole.Treasurer);
        var account = await fixture.AddMemberAsync(
            email: "tecnica@example.org",
            role: AppRole.Admin,
            systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/roles");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        var members = body.RootElement.GetProperty("members").EnumerateArray().ToList();
        var treasurerRow = Assert.Single(members, row =>
            row.GetProperty("memberId").GetInt32() == treasurer.Id);
        Assert.True(treasurerRow.GetProperty("treasurer").GetBoolean());
        Assert.False(treasurerRow.GetProperty("admin").GetBoolean());
        Assert.Equal(treasurer.MemberNumber, treasurerRow.GetProperty("memberNumber").GetInt32());

        var accounts = body.RootElement.GetProperty("systemAccounts").EnumerateArray().ToList();
        var accountRow = Assert.Single(accounts, row =>
            row.GetProperty("memberId").GetInt32() == account.Id);
        Assert.True(accountRow.GetProperty("isActive").GetBoolean());
        Assert.False(accountRow.GetProperty("isSelf").GetBoolean());
    }

    [Fact]
    public async Task Get_WithQuery_FiltersRoleHolders()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        await fixture.AddMemberAsync(email: "ana@example.org", role: AppRole.Secretary);
        await fixture.AddMemberAsync(email: "otra@example.org", role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/roles?query=ana@example.org");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        var members = body.RootElement.GetProperty("members").EnumerateArray().ToList();
        Assert.Single(members);
        Assert.Equal("ana@example.org", members[0].GetProperty("email").GetString());
    }

    [Fact]
    public async Task Get_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/roles");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/roles");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Update_AsAdmin_ReplacesRoles()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var member = await fixture.AddMemberAsync(
            email: "socia@example.org", role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{member.Id}",
            new { roles = new[] { "Secretary", "President" } },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var roles = await db.MemberRoles
            .Where(r => r.MemberId == member.Id)
            .Select(r => r.Role)
            .ToListAsync();
        Assert.Equal(2, roles.Count);
        Assert.Contains(AppRole.Secretary, roles);
        Assert.Contains(AppRole.President, roles);
    }

    [Fact]
    public async Task Update_EmptyRoles_RemovesEveryRole()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var member = await fixture.AddMemberAsync(
            email: "socia@example.org", role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{member.Id}",
            new { roles = Array.Empty<string>() },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.False(await db.MemberRoles.AnyAsync(r => r.MemberId == member.Id));
    }

    [Fact]
    public async Task Update_RemovingLastAdmin_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{admin.Id}",
            new { roles = Array.Empty<string>() },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.last_admin", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Update_SystemAccountWithoutAdmin_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var account = await fixture.AddMemberAsync(
            email: "tecnica@example.org",
            role: AppRole.Admin,
            systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{account.Id}",
            new { roles = new[] { "Treasurer" } },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "settings.system_account_only_admin",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Update_UnknownMember_Returns404()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            "/api/v1/roles/99999",
            new { roles = new[] { "Treasurer" } },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.member_not_found", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Update_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Put,
            "/api/v1/roles/1",
            new { roles = new[] { "Treasurer" } },
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Update_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Put,
            $"/api/v1/roles/{member.Id}",
            new { roles = new[] { "Treasurer" } },
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreateSystemAccount_AsAdmin_CreatesAdminAccount()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts",
            new { firstName = "Técnica Inventada", email = "tecnica@example.org" },
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        var memberId = body.RootElement.GetProperty("memberId").GetInt32();
        Assert.Equal($"/api/v1/roles/system-accounts/{memberId}", response.Headers.Location?.ToString());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = await db.Members.Include(m => m.Roles).SingleAsync(m => m.Id == memberId);
        Assert.True(account.IsSystemAccount);
        Assert.Null(account.MemberNumber);
        Assert.Equal([AppRole.Admin], account.Roles.Select(r => r.Role).ToList());
    }

    [Fact]
    public async Task CreateSystemAccount_TakenEmail_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        await fixture.AddMemberAsync(email: "ocupado@example.org");
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts",
            new { firstName = "Técnica Inventada", email = "ocupado@example.org" },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.email_taken", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task CreateSystemAccount_EmptyFields_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts",
            new { firstName = "", email = "" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal("required", FirstError(problem, "firstName"));
        Assert.Equal("required", FirstError(problem, "email"));
    }

    [Fact]
    public async Task CreateSystemAccount_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts",
            new { firstName = "Técnica", email = "tecnica@example.org" },
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateSystemAccount_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts",
            new { firstName = "Técnica", email = "tecnica@example.org" },
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeactivateAndActivate_SystemAccount_ChangesAccess()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var account = await fixture.AddMemberAsync(
            email: "tecnica@example.org",
            role: AppRole.Admin,
            systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var deactivate = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/roles/system-accounts/{account.Id}/deactivate",
            body: null,
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.NotNull((await db.Members.FindAsync(account.Id))?.LeftOn);
        }

        var activate = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/roles/system-accounts/{account.Id}/activate",
            body: null,
            csrf);
        Assert.Equal(HttpStatusCode.NoContent, activate.StatusCode);

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Null((await db.Members.FindAsync(account.Id))?.LeftOn);
        }
    }

    [Fact]
    public async Task Deactivate_OwnAccount_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var self = await fixture.AddMemberAsync(
            email: "yo@example.org", role: AppRole.Admin, systemAccount: true);
        using var client = fixture.AuthenticatedClient(self.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/roles/system-accounts/{self.Id}/deactivate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.own_account", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Deactivate_RealMember_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var member = await fixture.AddMemberAsync(email: "socia@example.org");
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            $"/api/v1/roles/system-accounts/{member.Id}/deactivate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.not_system_account", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Deactivate_UnknownAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts/99999/deactivate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "settings.system_account_not_found",
            problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Deactivate_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts/1/deactivate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Deactivate_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts/1/deactivate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Delete_SystemAccount_RemovesIt()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var account = await fixture.AddMemberAsync(
            email: "tecnica@example.org",
            role: AppRole.Admin,
            systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await DeleteAsync(
            client, $"/api/v1/roles/system-accounts/{account.Id}", csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null(await db.Members.FindAsync(account.Id));
    }

    [Fact]
    public async Task Delete_OwnAccount_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var self = await fixture.AddMemberAsync(
            email: "yo@example.org", role: AppRole.Admin, systemAccount: true);
        using var client = fixture.AuthenticatedClient(self.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await DeleteAsync(
            client, $"/api/v1/roles/system-accounts/{self.Id}", csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.own_account", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Delete_RealMember_ReturnsConflict()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(email: "admin@example.org", role: AppRole.Admin);
        var member = await fixture.AddMemberAsync(email: "socia@example.org");
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await DeleteAsync(
            client, $"/api/v1/roles/system-accounts/{member.Id}", csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("settings.not_system_account", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Delete_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await DeleteAsync(fixture.Client, "/api/v1/roles/system-accounts/1", csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Delete_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await DeleteAsync(
            client, "/api/v1/roles/system-accounts/1", csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Activate_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts/1/activate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Activate_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client,
            HttpMethod.Post,
            "/api/v1/roles/system-accounts/1/activate",
            body: null,
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
