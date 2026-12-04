using System.Net;
using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Api.Members;

// Escrituras de la API de socios: alta, edicion, baja, correccion de baja,
// reingreso, invitaciones, conversion en cuenta tecnica y anonimizacion.
public sealed class MembersWriteEndpointsTests
{
    private static object MemberBody(
        string email,
        int memberNumber,
        string? firstName = "Núria",
        string lastName = "Pou Estel",
        string? joinedOn = "2027-01-15",
        string? phone = null) => new
        {
            memberNumber,
            firstName,
            lastName,
            email,
            phone,
            nationalId = (string?)null,
            alias = (string?)null,
            coHolderName = (string?)null,
            joinedOn,
            recurringFeeTypeId = (int?)null,
            recurringFeeAmount = (decimal?)null,
            sendInvitation = false,
        };

    [Fact]
    public async Task Create_RegistersMember_AndReturnsLocation()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;
        var email = MembersApi.Email("alta");

        var response = await MembersApi.PostJsonAsync(
            client,
            "/api/v1/members",
            MemberBody(email, memberNumber: 5001, phone: "600000001"),
            csrf);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        var id = body.RootElement.GetProperty("id").GetInt32();
        Assert.Equal($"/api/v1/members/{id}", response.Headers.Location?.ToString());

        var stored = await MembersApi.GetMemberAsync(fixture, id);
        Assert.Equal(email, stored.Email);
        Assert.Equal(5001, stored.MemberNumber);
        Assert.Equal("600000001", stored.Phone);
    }

    [Fact]
    public async Task Create_WithTakenEmail_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var existing = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            "/api/v1/members",
            MemberBody(existing.Email!, memberNumber: 5002),
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "email_taken",
            problem.RootElement.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task Create_WithoutFirstName_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            "/api/v1/members",
            new
            {
                memberNumber = 5003,
                firstName = "",
                lastName = "Pou Estel",
                email = MembersApi.Email("sin-nombre"),
                joinedOn = "2027-01-15",
                sendInvitation = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("firstName")[0].GetString());
    }

    [Fact]
    public async Task Create_WithoutJoinedOn_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            "/api/v1/members",
            new
            {
                memberNumber = 5004,
                firstName = "Núria",
                lastName = "Pou Estel",
                email = MembersApi.Email("sin-fecha"),
                sendInvitation = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("joinedOn")[0].GetString());
    }

    [Fact]
    public async Task Create_TooLongFields_ReturnsTooLongCodes()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            "/api/v1/members",
            new
            {
                memberNumber = 5005,
                firstName = new string('a', 101),
                lastName = new string('b', 151),
                email = MembersApi.Email("largos"),
                phone = new string('1', 31),
                nationalId = new string('x', 21),
                alias = new string('c', 101),
                coHolderName = new string('d', 201),
                joinedOn = "2027-01-15",
                sendInvitation = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        var errors = problem.RootElement.GetProperty("errors");
        foreach (var field in new[]
                 {
                     "firstName", "lastName", "phone", "nationalId", "alias", "coHolderName",
                 })
        {
            Assert.Equal("too_long", errors.GetProperty(field)[0].GetString());
        }
    }

    [Fact]
    public async Task Update_TooLongAlias_ReturnsTooLongCode()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{member.Id}",
            new
            {
                memberNumber = member.MemberNumber!.Value,
                firstName = "Núria",
                lastName = "Pou Estel",
                email = member.Email,
                phone = (string?)null,
                nationalId = (string?)null,
                alias = new string('c', 101),
                coHolderName = (string?)null,
                joinedOn = "2027-01-15",
                sendInvitation = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "too_long",
            problem.RootElement.GetProperty("errors").GetProperty("alias")[0].GetString());
    }

    [Fact]
    public async Task Update_ChangesFields_AndReturnsMember()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{member.Id}",
            MemberBody(member.Email!, member.MemberNumber!.Value, phone: "600000002"),
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal("600000002", body.RootElement.GetProperty("phone").GetString());
        Assert.Equal("600000002", (await MembersApi.GetMemberAsync(fixture, member.Id)).Phone);
    }

    [Fact]
    public async Task Update_EmailOfRoleHolder_AllowedForSecretary()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (secretaryClient, secretaryCsrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = secretaryClient;
        var newEmail = MembersApi.Email("cargo");

        var asSecretary = await MembersApi.PutJsonAsync(
            secretaryClient,
            $"/api/v1/members/{treasurer.Id}",
            MemberBody(newEmail, treasurer.MemberNumber!.Value),
            secretaryCsrf);

        Assert.Equal(HttpStatusCode.OK, asSecretary.StatusCode);
        Assert.Equal(newEmail, (await MembersApi.GetMemberAsync(fixture, treasurer.Id)).Email);
    }

    [Theory]
    [InlineData(AppRole.Treasurer)]
    [InlineData(AppRole.President)]
    public async Task ChangeEmail_OfRoleHolder_AllowedForBoardWithoutSecretary(AppRole role)
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, role);
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);
        using var _ = client;
        var newEmail = MembersApi.Email("cargo");

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{treasurer.Id}/email",
            new { email = newEmail },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(newEmail, (await MembersApi.GetMemberAsync(fixture, treasurer.Id)).Email);

        // El historial guarda quien lo cambio y solo el nombre del campo.
        var history = await client.GetAsync($"/api/v1/members/{treasurer.Id}/history");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(history);
        var entry = body.RootElement.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("kind").GetString() == "DataChanged");
        Assert.Equal("Email", entry.GetProperty("details").GetString());
        Assert.Equal(actor.Id, entry.GetProperty("byMemberId").GetInt32());
        Assert.Equal(actor.FullName, entry.GetProperty("actorName").GetString());
    }

    [Theory]
    [InlineData(AppRole.Treasurer)]
    [InlineData(AppRole.President)]
    public async Task ChangeEmail_OfPlainMember_ForbiddenForBoardWithoutSecretary(AppRole role)
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, role);
        var plain = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);
        using var _ = client;
        var newEmail = MembersApi.Email("sense");

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{plain.Id}/email",
            new { email = newEmail },
            csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("auth.forbidden", await MembersApi.ReadCodeAsync(response));
        Assert.NotEqual(newEmail, (await MembersApi.GetMemberAsync(fixture, plain.Id)).Email);
    }

    [Fact]
    public async Task ChangeEmail_OfPlainMember_AllowedForSecretary()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var plain = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;
        var newEmail = MembersApi.Email("sense");

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{plain.Id}/email",
            new { email = newEmail },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(newEmail, (await MembersApi.GetMemberAsync(fixture, plain.Id)).Email);
    }

    [Fact]
    public async Task ChangeEmail_InvalidEmail_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var treasurer = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var target = await MembersApi.AddMemberAsync(fixture, AppRole.President);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, treasurer.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{target.Id}/email",
            new { email = "no-es-un-email" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal("validation.failed", problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(
            "invalid_email",
            problem.RootElement.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task Update_AnonymizedMember_ReturnsConflictCode()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var tracked = await db.Members.SingleAsync(m => m.Id == member.Id);
            tracked.AnonymizedAtUtc = fixture.Time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }

        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{member.Id}",
            MemberBody("nueva@example.org", member.MemberNumber!.Value),
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.anonymized", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Leave_SetsLeftOn_AndSecondLeaveIsConflict()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var first = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/leave",
            new { leftOn = "2027-03-31", leaveReason = "Voluntary" },
            csrf);
        var second = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/leave",
            new { leftOn = "2027-03-31", leaveReason = "Voluntary" },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        var stored = await MembersApi.GetMemberAsync(fixture, member.Id);
        Assert.Equal(new DateOnly(2027, 3, 31), stored.LeftOn);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("members.already_left", await MembersApi.ReadCodeAsync(second));
    }

    [Fact]
    public async Task Leave_WithoutReason_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/leave",
            new { leftOn = "2027-03-31" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("leaveReason")[0].GetString());
    }

    [Fact]
    public async Task Leave_LastActiveAdmin_ReturnsConflictCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{admin.Id}/leave",
            new { leftOn = "2027-03-31", leaveReason = "Voluntary" },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.last_active_admin", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Leave_OfSystemAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var account = await MembersApi.AddMemberAsync(fixture, systemAccount: true);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{account.Id}/leave",
            new { leftOn = "2027-03-31", leaveReason = "Voluntary" },
            csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task UpdateLeave_CorrectsDate_AndActiveMemberIs404()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var active = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/leave",
            new { leftOn = "2026-02-28", leaveReason = "Other" },
            csrf);
        var onActive = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{active.Id}/leave",
            new { leftOn = "2026-02-28", leaveReason = "Other" },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await MembersApi.GetMemberAsync(fixture, left.Id);
        Assert.Equal(new DateOnly(2026, 2, 28), stored.LeftOn);
        Assert.Equal(LeaveReason.Other, stored.LeaveReason);
        Assert.Equal(HttpStatusCode.NotFound, onActive.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(onActive));
    }

    [Fact]
    public async Task Rejoin_ActivatesMember_AndActiveMemberIsConflict()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var active = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/rejoin",
            new { joinedOn = "2027-04-01" },
            csrf);
        var onActive = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{active.Id}/rejoin",
            new { joinedOn = "2027-04-01" },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await MembersApi.GetMemberAsync(fixture, left.Id);
        Assert.Null(stored.LeftOn);
        Assert.Equal(new DateOnly(2027, 4, 1), stored.JoinedOn);
        Assert.Equal(HttpStatusCode.Conflict, onActive.StatusCode);
        Assert.Equal("members.already_active", await MembersApi.ReadCodeAsync(onActive));
    }

    [Fact]
    public async Task Rejoin_WithoutDate_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/rejoin",
            new { },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "required",
            problem.RootElement.GetProperty("errors").GetProperty("joinedOn")[0].GetString());
    }

    [Fact]
    public async Task Rejoin_WithoutEmail_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var tracked = await db.Members.SingleAsync(m => m.Id == left.Id);
            tracked.Email = null;
            await db.SaveChangesAsync();
        }

        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/rejoin",
            new { joinedOn = "2027-04-01" },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await ApiFixture.ReadProblemAsync(response);
        Assert.Equal(
            "email_required",
            problem.RootElement.GetProperty("errors").GetProperty("email")[0].GetString());
    }

    [Fact]
    public async Task Invite_EnqueuesEmail_AndReturnsSent()
    {
        using var fixture = new ApiFixture(configureServices: services =>
            services.PostConfigure<AuthOptions>(options =>
                options.PublicBaseUrl = "https://asocia.example.org"));
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{member.Id}/invitations", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.True(body.RootElement.GetProperty("sent").GetBoolean());
        Assert.NotNull((await MembersApi.GetMemberAsync(fixture, member.Id)).InvitedAtUtc);
        Assert.Equal(1, await MembersApi.CountOutboxAsync(fixture));
    }

    [Fact]
    public async Task Invite_LeftMember_ReturnsNotSent()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{left.Id}/invitations", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.False(body.RootElement.GetProperty("sent").GetBoolean());
    }

    [Fact]
    public async Task Invite_SystemAccount_Returns404()
    {
        using var fixture = new ApiFixture();
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var account = await MembersApi.AddMemberAsync(fixture, systemAccount: true);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client, $"/api/v1/members/{account.Id}/invitations", new { }, csrf);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("members.not_found", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task InviteNeverLoggedIn_InvitesOnlyMembersWithoutLogin()
    {
        using var fixture = new ApiFixture(configureServices: services =>
            services.PostConfigure<AuthOptions>(options =>
                options.PublicBaseUrl = "https://asocia.example.org"));
        var secretary = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        await MembersApi.AddMemberAsync(fixture);
        await MembersApi.AddMemberAsync(fixture);
        var alreadyIn = await MembersApi.AddMemberAsync(fixture);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var tracked = await db.Members.SingleAsync(m => m.Id == alreadyIn.Id);
            tracked.LastLoginAtUtc = fixture.Time.GetUtcNow().UtcDateTime;
            var acting = await db.Members.SingleAsync(m => m.Id == secretary.Id);
            acting.LastLoginAtUtc = fixture.Time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }

        var (client, csrf) = await MembersApi.SignedInAsync(fixture, secretary.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client, "/api/v1/members/invitations", new { }, csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(2, body.RootElement.GetProperty("sent").GetInt32());
    }

    [Fact]
    public async Task ConvertToSystemAccount_RemovesMemberNumber()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/convert-to-system-account",
            new { },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await MembersApi.GetMemberAsync(fixture, member.Id);
        Assert.True(stored.IsSystemAccount);
        Assert.Null(stored.MemberNumber);
    }

    [Fact]
    public async Task ConvertToSystemAccount_WithFees_ReturnsConflictCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        await MembersApi.AddFeeChargeAsync(fixture, member.Id);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/convert-to-system-account",
            new { },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.member_has_data", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task ConvertToSystemAccount_WithoutAdminRole_ReturnsConflictCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/convert-to-system-account",
            new { },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.not_admin", await MembersApi.ReadCodeAsync(response));
    }

    [Theory]
    [InlineData(AppRole.Treasurer)]
    [InlineData(AppRole.President)]
    public async Task Anonymize_AllowedForTreasurerAndPresident(AppRole role)
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, role);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/anonymize",
            new
            {
                confirmation = left.MemberNumber!.Value.ToString(),
                atMemberRequest = true,
            },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull((await MembersApi.GetMemberAsync(fixture, left.Id)).AnonymizedAtUtc);
    }

    [Fact]
    public async Task Anonymize_AtMemberRequest_ErasesPersonalData()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;
        var number = left.MemberNumber!.Value.ToString();

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/anonymize",
            new { confirmation = number, atMemberRequest = true },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var stored = await MembersApi.GetMemberAsync(fixture, left.Id);
        Assert.Equal("Exsocio", stored.FirstName);
        Assert.Equal($"nº {number}", stored.LastName);
        Assert.Equal($"anon-{left.Id}@anonimizado.invalid", stored.Email);
        Assert.NotNull(stored.AnonymizedAtUtc);
    }

    [Fact]
    public async Task Anonymize_WrongConfirmation_ReturnsCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/anonymize",
            new { confirmation = "0", atMemberRequest = true },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("members.confirmation_mismatch", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Anonymize_ActiveMember_ReturnsConflictCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{member.Id}/anonymize",
            new { confirmation = member.MemberNumber!.Value.ToString(), atMemberRequest = true },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.not_left", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Anonymize_WithoutSuppressionRequest_ReturnsRetentionCode()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/anonymize",
            new
            {
                confirmation = left.MemberNumber!.Value.ToString(),
                atMemberRequest = false,
            },
            csrf);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("members.retention_not_elapsed", await MembersApi.ReadCodeAsync(response));
    }

    [Fact]
    public async Task Anonymize_WithoutConfirmation_ReturnsValidationFailed()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var left = await MembersApi.AddLeftMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, admin.Id);
        using var _ = client;

        var response = await MembersApi.PostJsonAsync(
            client,
            $"/api/v1/members/{left.Id}/anonymize",
            new { confirmation = "", atMemberRequest = true },
            csrf);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await MembersApi.ReadCodeAsync(response));
    }
}
