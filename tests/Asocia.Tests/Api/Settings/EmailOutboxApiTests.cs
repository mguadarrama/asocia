using System.Net;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Asocia.Tests.Api.Settings.SettingsApiTestClient;

namespace Asocia.Tests.Api.Settings;

// API de Ajustes → Emails: estado de la cola y reintento de los fallidos.
// Solo Admin, como la página. Nunca se expone el cuerpo de un email.
public sealed class EmailOutboxApiTests
{
    private static async Task SeedOutboxAsync(ApiFixture fixture)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var failed = TestData.Outbox(EmailPriority.Normal);
        failed.Status = OutboxStatus.Failed;
        failed.Attempts = 3;
        failed.LastError = "Error inventado de prueba";

        var pending = TestData.Outbox(EmailPriority.High);

        db.OutboxMessages.AddRange(failed, pending);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Get_AsAdmin_ReturnsStatsAndFailedMessages()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        await SeedOutboxAsync(fixture);
        using var client = fixture.AuthenticatedClient(admin.Id);

        var response = await client.GetAsync("/api/v1/email/outbox");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        var stats = body.RootElement.GetProperty("stats");
        Assert.Equal(1, stats.GetProperty("pending").GetInt32());
        Assert.Equal(1, stats.GetProperty("failed").GetInt32());
        Assert.Equal(0, stats.GetProperty("sentToday").GetInt32());
        Assert.Equal(300, stats.GetProperty("dailyLimit").GetInt32());

        var failed = body.RootElement.GetProperty("failedMessages").EnumerateArray().ToList();
        var message = Assert.Single(failed);
        Assert.Equal("socia@example.org", message.GetProperty("toAddress").GetString());
        Assert.Equal("Asunto de prueba", message.GetProperty("subject").GetString());
        Assert.Equal(3, message.GetProperty("attempts").GetInt32());
        Assert.Equal("Error inventado de prueba", message.GetProperty("lastError").GetString());
        Assert.False(message.TryGetProperty("body", out _));
        Assert.False(message.TryGetProperty("htmlBody", out _));
    }

    [Fact]
    public async Task Get_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();

        var response = await fixture.Client.GetAsync("/api/v1/email/outbox");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Get_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        using var client = fixture.AuthenticatedClient(member.Id);

        var response = await client.GetAsync("/api/v1/email/outbox");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Retry_AsAdmin_ReturnsFailedToPending()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        await SeedOutboxAsync(fixture);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client, HttpMethod.Post, "/api/v1/email/outbox/retry", body: null, csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(1, body.RootElement.GetProperty("retried").GetInt32());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.False(await db.OutboxMessages.AnyAsync(m => m.Status == OutboxStatus.Failed));
        Assert.Equal(2, await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Pending));
    }

    [Fact]
    public async Task Retry_WithoutFailed_ReturnsZero()
    {
        using var fixture = new ApiFixture();
        var admin = await fixture.AddMemberAsync(role: AppRole.Admin);
        using var client = fixture.AuthenticatedClient(admin.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client, HttpMethod.Post, "/api/v1/email/outbox/retry", body: null, csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(0, body.RootElement.GetProperty("retried").GetInt32());
    }

    [Fact]
    public async Task Retry_WithoutSession_Returns401()
    {
        using var fixture = new ApiFixture();
        var csrf = await GetCsrfAsync(fixture.Client);

        var response = await SendJsonAsync(
            fixture.Client, HttpMethod.Post, "/api/v1/email/outbox/retry", body: null, csrf);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Retry_AsMemberWithoutAdmin_Returns403()
    {
        using var fixture = new ApiFixture();
        var member = await fixture.AddMemberAsync();
        using var client = fixture.AuthenticatedClient(member.Id);
        var csrf = await GetCsrfAsync(client);

        var response = await SendJsonAsync(
            client, HttpMethod.Post, "/api/v1/email/outbox/retry", body: null, csrf);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
