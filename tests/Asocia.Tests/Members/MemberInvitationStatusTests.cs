using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Api;
using Asocia.Tests.Api.Members;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 247: la ficha devuelve el estado del ultimo email de invitacion, sin
// enseñar la cola. Los valores son none, pending, sent y failed.
public sealed class MemberInvitationStatusTests
{
    private static async Task AddInvitationAsync(
        ApiFixture fixture,
        Member member,
        OutboxStatus status,
        int minutesAgo = 0)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = fixture.Time.GetUtcNow().UtcDateTime.AddMinutes(-minutesAgo);
        db.OutboxMessages.Add(new OutboxMessage
        {
            ToAddress = member.Email!,
            MemberId = member.Id,
            Subject = "Te invitamos a entrar",
            HtmlBody = "<p>Hola</p>",
            TextBody = "Hola",
            Priority = EmailPriority.Normal,
            Status = status,
            Attempts = 0,
            NotBeforeUtc = now,
            CreatedAtUtc = now,
            SentAtUtc = status == OutboxStatus.Sent ? now : null,
            Category = MemberEmailCategories.Invitation,
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Details_WithoutInvitations_ReturnsNone()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync($"/api/v1/members/{member.Id}");

        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(
            MemberInvitationStatus.None,
            body.RootElement.GetProperty("invitationStatus").GetString());
        Assert.Equal(
            System.Text.Json.JsonValueKind.Null,
            body.RootElement.GetProperty("invitationStatusAtUtc").ValueKind);
    }

    [Theory]
    [InlineData(OutboxStatus.Pending, MemberInvitationStatus.Pending)]
    [InlineData(OutboxStatus.Sent, MemberInvitationStatus.Sent)]
    [InlineData(OutboxStatus.Failed, MemberInvitationStatus.Failed)]
    public async Task Details_ReturnsLatestInvitationStatus(
        OutboxStatus outboxStatus, string expected)
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        await AddInvitationAsync(fixture, member, outboxStatus);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync($"/api/v1/members/{member.Id}");

        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(
            expected, body.RootElement.GetProperty("invitationStatus").GetString());
        Assert.NotEqual(
            System.Text.Json.JsonValueKind.Null,
            body.RootElement.GetProperty("invitationStatusAtUtc").ValueKind);
    }

    [Fact]
    public async Task Details_WithSeveralInvitations_UsesTheLatest()
    {
        using var fixture = new ApiFixture();
        var admin = await MembersApi.AddMemberAsync(fixture, AppRole.Admin);
        var member = await MembersApi.AddMemberAsync(fixture);
        await AddInvitationAsync(fixture, member, OutboxStatus.Sent, minutesAgo: 10);
        await AddInvitationAsync(fixture, member, OutboxStatus.Failed, minutesAgo: 1);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync($"/api/v1/members/{member.Id}");

        using var body = await MembersApi.ReadJsonAsync(response);
        Assert.Equal(
            MemberInvitationStatus.Failed,
            body.RootElement.GetProperty("invitationStatus").GetString());
    }
}
