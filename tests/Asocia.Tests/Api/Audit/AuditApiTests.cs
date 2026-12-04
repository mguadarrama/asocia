using System.Net;
using Asocia.Core.Audit;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Api;
using Asocia.Tests.Api.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Api.Audit;

// Tarea 247: el registro guarda las exportaciones, lo que hace el Admin y las
// acciones sensibles de cualquier cargo. Tambien comprueba que un GET normal
// del Admin no se registra y que solo Presidente y Admin pueden consultarlo.
public sealed class AuditApiTests
{
    private static object MemberBody(string email, int memberNumber) => new
    {
        memberNumber,
        firstName = "Núria",
        lastName = "Pou Estel",
        email,
        phone = (string?)null,
        nationalId = (string?)null,
        alias = (string?)null,
        coHolderName = (string?)null,
        joinedOn = "2027-01-15",
        recurringFeeTypeId = (int?)null,
        recurringFeeAmount = (decimal?)null,
        sendInvitation = false,
    };

    private static async Task<List<AuditEntry>> EntriesAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.AuditEntries.AsNoTracking().OrderBy(e => e.Id).ToListAsync();
    }

    [Theory]
    [InlineData(AppRole.Secretary)]
    [InlineData(AppRole.Admin)]
    public async Task Export_IsRecorded_ForAnyRoleThatCanDownload(AppRole role)
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, role);
        using var client = fixture.AuthenticatedClient(actor.Id);

        var response = await client.GetAsync("/api/v1/members/export");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesAsync(fixture));
        Assert.Equal(AuditActions.MembersExport, entry.Action);
        Assert.Equal(actor.Id, entry.ActorMemberId);
        Assert.Equal(role.ToString(), entry.ActorRoles);
    }

    [Fact]
    public async Task AdminGet_IsNotRecorded()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await EntriesAsync(fixture));
    }

    [Fact]
    public async Task AdminWrite_IsRecordedWithRouteTemplateAndMethod()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            "/api/v1/members",
            MemberBody(MembersApi.Email("audit"), 5101),
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entry = Assert.Single(await EntriesAsync(fixture));
        Assert.Equal(AuditActions.AdminAction, entry.Action);
        Assert.Equal(admin.Id, entry.ActorMemberId);
        Assert.Equal("Admin", entry.ActorRoles);
        Assert.Equal("/members", entry.TargetType);
        Assert.Null(entry.TargetId);
        Assert.Equal("POST", entry.Details);
    }

    [Fact]
    public async Task AdminWrite_RecordsTargetId_AndTheSpecificAction()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var president = await MembersApi.AddMemberAsync(fixture, AppRole.President);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{president.Id}/email",
            new { email = MembersApi.Email("nuevo-cargo") },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var entries = await EntriesAsync(fixture);
        Assert.Contains(entries, e =>
            e.Action == AuditActions.AdminAction
            && e.TargetType == "/members/{id}/email"
            && e.TargetId == president.Id.ToString()
            && e.Details == "PUT");
        Assert.Contains(entries, e =>
            e.Action == AuditActions.MembersChangeEmail
            && e.TargetType == "member"
            && e.TargetId == president.Id.ToString());
    }

    [Fact]
    public async Task Anonymize_IsRecordedForNonAdminBoardRole()
    {
        using var fixture = new ApiFixture();
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/anonymize",
            new { confirmation = left.MemberNumber!.Value.ToString(), atMemberRequest = true },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var entry = Assert.Single(await EntriesAsync(fixture));
        Assert.Equal(AuditActions.MembersAnonymize, entry.Action);
        Assert.Equal(treasurer.Id, entry.ActorMemberId);
        Assert.Equal("Treasurer", entry.ActorRoles);
        Assert.Equal(left.Id.ToString(), entry.TargetId);
    }

    [Fact]
    public async Task ChangeEmail_IsRecordedForNonAdminBoardRole()
    {
        using var fixture = new ApiFixture();
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{secretary.Id}/email",
            new { email = MembersApi.Email("nuevo") },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var entry = Assert.Single(await EntriesAsync(fixture));
        Assert.Equal(AuditActions.MembersChangeEmail, entry.Action);
        Assert.Equal(treasurer.Id, entry.ActorMemberId);
        Assert.Equal("Treasurer", entry.ActorRoles);
    }

    [Fact]
    public async Task FullEdit_ChangingEmailOfRoleHolder_IsRecorded()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var president = await MembersApi.AddMemberAsync(fixture, AppRole.President);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{president.Id}",
            MemberBody(MembersApi.Email("cargo-editado"), president.MemberNumber!.Value),
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entry = Assert.Single(await EntriesAsync(fixture));
        Assert.Equal(AuditActions.MembersChangeEmail, entry.Action);
        Assert.Equal(secretary.Id, entry.ActorMemberId);
        Assert.Equal(president.Id.ToString(), entry.TargetId);
    }

    [Theory]
    [InlineData(AppRole.President, HttpStatusCode.OK)]
    [InlineData(AppRole.Admin, HttpStatusCode.OK)]
    [InlineData(AppRole.Treasurer, HttpStatusCode.Forbidden)]
    [InlineData(AppRole.Secretary, HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Forbidden)]
    public async Task List_OnlyPresidentAndAdminCanRead(
        AppRole? role, HttpStatusCode expected)
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, role);
        using var client = fixture.AuthenticatedClient(actor.Id);

        var response = await client.GetAsync("/api/v1/audit");

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task List_ReturnsNewestFirst_WithActorNameAndPagination()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var now = fixture.Time.GetUtcNow().UtcDateTime;
            db.AuditEntries.AddRange(
                new AuditEntry
                {
                    OccurredAtUtc = now.AddMinutes(-10),
                    ActorMemberId = admin.Id,
                    ActorRoles = "Admin",
                    Action = AuditActions.MembersExport,
                },
                new AuditEntry
                {
                    OccurredAtUtc = now,
                    ActorMemberId = admin.Id,
                    ActorRoles = "Admin",
                    Action = AuditActions.AdminAction,
                    TargetType = "/members/{id}",
                    TargetId = "7",
                    Details = "PUT",
                });
            await db.SaveChangesAsync();
        }

        using var client = fixture.AuthenticatedClient(admin.Id);
        var response = await client.GetAsync("/api/v1/audit?page=1&pageSize=1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(2, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(2, body.RootElement.GetProperty("totalPages").GetInt32());
        var item = Assert.Single(body.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(AuditActions.AdminAction, item.GetProperty("action").GetString());
        Assert.Equal(admin.FullName, item.GetProperty("actorName").GetString());
        Assert.Equal("7", item.GetProperty("targetId").GetString());
    }

    [Fact]
    public async Task List_InvalidPageSize_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/audit?pageSize=500");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "range",
            problem.RootElement.GetProperty("errors").GetProperty("pageSize")[0].GetString());
    }
}
