using System.Net;
using System.Text.Json;
using Asocia.Core.Members;

namespace Asocia.Tests.Api.Members;

// Lecturas de la API de socios: lista, ficha, historial y los datos de los
// formularios. Mismos filtros, orden y paginacion que Pages/Members.
public sealed class MembersReadEndpointsTests
{
    [Fact]
    public async Task List_ReturnsActiveRealMembers_WithPaginationAndStatus()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        await MembersApi.AddLeftMemberAsync(fixture);
        await MembersApi.AddMemberAsync(fixture, systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members?page=1&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal("active", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, body.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(10, body.RootElement.GetProperty("pageSize").GetInt32());
        var ids = body.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32())
            .ToList();
        Assert.Contains(admin.Id, ids);
        Assert.Contains(secretary.Id, ids);
    }

    [Fact]
    public async Task List_WithAll_IncludesLeftMembers_ButNeverSystemAccounts()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        await MembersApi.AddMemberAsync(fixture, systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members?status=all&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal("all", body.RootElement.GetProperty("status").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("totalCount").GetInt32());
        var ids = body.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("id").GetInt32())
            .ToList();
        Assert.Contains(left.Id, ids);
    }

    [Fact]
    public async Task List_InvalidPageSize_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members?pageSize=500");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "range",
            problem.RootElement.GetProperty("errors").GetProperty("pageSize")[0].GetString());
    }

    [Fact]
    public async Task Details_ReturnsMemberAndActionFlags()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync($"/api/v1/members/{member.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        var details = body.RootElement.GetProperty("member");
        Assert.Equal(member.Id, details.GetProperty("id").GetInt32());
        Assert.Equal(member.Email, details.GetProperty("email").GetString());
        Assert.True(details.GetProperty("isActive").GetBoolean());
        Assert.False(body.RootElement.GetProperty("isAnonymized").GetBoolean());
        Assert.False(body.RootElement.GetProperty("canAnonymize").GetBoolean());
        Assert.False(body.RootElement.GetProperty("canConvertToSystemAccount").GetBoolean());
    }

    [Fact]
    public async Task Details_OfSystemAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var account = await MembersApi.AddMemberAsync(fixture, systemAccount: true);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync($"/api/v1/members/{account.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task History_ReturnsEntriesWithActorName()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        await MembersApi.AddHistoryAsync(fixture, member.Id, admin.Id, MemberHistoryKind.Joined);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync($"/api/v1/members/{member.Id}/history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        var entry = body.RootElement.GetProperty("items")[0];
        Assert.Equal("Joined", entry.GetProperty("kind").GetString());
        Assert.Equal(admin.FullName, entry.GetProperty("actorName").GetString());
    }

    [Fact]
    public async Task CreateForm_ReturnsNextNumberTodayAndMonthlyFeeTypes()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var feeType = await MembersApi.AddMonthlyFeeTypeAsync(fixture, "Mensual inventada");
        using var client = fixture.AuthenticatedClient(secretary.Id);

        var response = await client.GetAsync("/api/v1/members/new");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(
            (secretary.MemberNumber ?? 0) + 1,
            body.RootElement.GetProperty("nextMemberNumber").GetInt32());
        Assert.Equal("2027-04-01", body.RootElement.GetProperty("today").GetString());
        var types = body.RootElement.GetProperty("monthlyFeeTypes");
        Assert.Contains(
            types.EnumerateArray(),
            t => t.GetProperty("id").GetInt32() == feeType.Id
                && t.GetProperty("name").GetString() == "Mensual inventada");
    }

    [Fact]
    public async Task EditForm_SecretaryAndAdminCanEditEmailOfRoleHolder()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        using var secretaryClient = fixture.AuthenticatedClient(secretary.Id);
        using var adminClient = fixture.AuthenticatedClient(admin.Id);

        var asSecretary = await secretaryClient.GetAsync(
            $"/api/v1/members/{treasurer.Id}/edit-form");
        var asAdmin = await adminClient.GetAsync($"/api/v1/members/{treasurer.Id}/edit-form");

        using var secretaryBody = await MembersApi.ReadJsonAsync(asSecretary);
        using var adminBody = await MembersApi.ReadJsonAsync(asAdmin);
        Assert.True(secretaryBody.RootElement.GetProperty("canEditEmail").GetBoolean());
        Assert.True(adminBody.RootElement.GetProperty("canEditEmail").GetBoolean());
    }

    [Theory]
    [InlineData(AppRole.Treasurer, true)]
    [InlineData(null, false)]
    public async Task Details_ReturnsHasBoardRole(AppRole? role, bool expected)
    {
        using var fixture = new ApiFixture();
        var reader = await MembersApi.AddMemberAsync(fixture, AppRole.President);
        var target = await MembersApi.AddMemberAsync(fixture, role);
        using var client = fixture.AuthenticatedClient(reader.Id);

        var response = await client.GetAsync($"/api/v1/members/{target.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(expected, body.RootElement.GetProperty("hasBoardRole").GetBoolean());
    }

    [Fact]
    public async Task LeaveForm_ReturnsDefaultDateAndChargesToCancel()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(secretary.Id);

        var response = await client.GetAsync($"/api/v1/members/{member.Id}/leave-form");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal("2027-04-01", body.RootElement.GetProperty("defaultLeftOn").GetString());
        Assert.Equal(0, body.RootElement.GetProperty("chargesToCancel").GetInt32());
        Assert.Equal(member.Id, body.RootElement.GetProperty("member").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task RejoinForm_ReturnsMemberAndToday()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(secretary.Id);

        var response = await client.GetAsync($"/api/v1/members/{left.Id}/rejoin-form");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal("2027-04-01", body.RootElement.GetProperty("today").GetString());
        Assert.False(body.RootElement.GetProperty("member").GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task EditForm_OfSystemAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var account = await MembersApi.AddMemberAsync(fixture, systemAccount: true);
        using var client = fixture.AuthenticatedClient(secretary.Id);

        var response = await client.GetAsync($"/api/v1/members/{account.Id}/edit-form");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Details_OfMissingMember_Returns404()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/members/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
    }
}
