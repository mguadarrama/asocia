using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 058: una cuenta técnica no es un socio. Cualquier id suyo en
// Pages/Members devuelve 404, también en los POST manipulados; solo se
// gestiona desde Ajustes → Roles.
public sealed class SystemAccountAccessTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<int> SeedSecretaryAsync(AsociaWebFactory factory) =>
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 1,
            firstName: "Secretaria", lastName: "Junta", roles: AppRole.Secretary);

    private static async Task<int> SeedAdminAsync(AsociaWebFactory factory) =>
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "admin@example.org", number: 2,
            firstName: "Ada", lastName: "Ministra", roles: AppRole.Admin);

    private static async Task<int> CreateSystemAccountAsync(
        AsociaWebFactory factory, string email = "tecnic@example.org")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var (account, error) = await SystemAccountService.CreateAsync(
            db, factory.Time, "Tecnic Inventat", email);
        Assert.Equal(SystemAccountError.None, error);
        return account!.Id;
    }

    private static async Task DeactivateSystemAccountAsync(
        AsociaWebFactory factory, int accountId, int actorId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var error = await SystemAccountService.SetActiveAsync(
            db, factory.Time, accountId, active: false, currentMemberId: actorId);
        Assert.Equal(SystemAccountError.None, error);
    }

    // Reutiliza el token antiforgery de la lista (la página destino da 404,
    // así que no se puede pedir el token ahí).
    private static async Task<HttpResponseMessage> PostFromListAsync(
        HttpClient client, int memberId, string url, Dictionary<string, string?> fields)
    {
        var html = await MembersTestHelper.GetStringAsync(client, memberId, "/Members");
        fields["__RequestVerificationToken"] = MembersTestHelper.ExtractAntiforgeryToken(html);
        using var content = new FormUrlEncodedContent(fields!);
        var post = MembersTestHelper.Authed(HttpMethod.Post, url, memberId);
        post.Content = content;
        return await client.SendAsync(post);
    }

    [Fact]
    public async Task SystemAccountId_Returns404_OnEveryMembersPage()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var accountId = await CreateSystemAccountAsync(factory);

        foreach (var url in new[]
        {
            $"/Members/Edit/{accountId}",
            $"/Members/Leave/{accountId}",
            $"/Members/Rejoin/{accountId}",
            $"/Members/Details/{accountId}",
        })
        {
            var response = await MembersTestHelper.SendAsync(
                client, HttpMethod.Get, url, secretaryId);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Fact]
    public async Task DeactivatedSystemAccount_EditLeave_Returns404()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var adminId = await SeedAdminAsync(factory);
        var accountId = await CreateSystemAccountAsync(factory);
        await DeactivateSystemAccountAsync(factory, accountId, adminId);

        var response = await MembersTestHelper.SendAsync(
            client, HttpMethod.Get, $"/Members/EditLeave/{accountId}", secretaryId);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostLeave_SystemAccount_Returns404_AndStaysActive()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        await SeedAdminAsync(factory);
        var accountId = await CreateSystemAccountAsync(factory);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await PostFromListAsync(
            client, secretaryId, $"/Members/Leave/{accountId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = today.ToString("yyyy-MM-dd"),
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null((await db.Members.FindAsync(accountId))!.LeftOn);
    }

    [Fact]
    public async Task PostRejoin_SystemAccount_Returns404_AndStaysInactive()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var adminId = await SeedAdminAsync(factory);
        var accountId = await CreateSystemAccountAsync(factory);
        await DeactivateSystemAccountAsync(factory, accountId, adminId);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await PostFromListAsync(
            client, secretaryId, $"/Members/Rejoin/{accountId}",
            new Dictionary<string, string?>
            {
                ["NewJoinedOn"] = today.ToString("yyyy-MM-dd"),
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.NotNull((await db.Members.FindAsync(accountId))!.LeftOn);
    }

    [Fact]
    public async Task Service_LeaveAsync_RejectsSystemAccount()
    {
        using var factory = CreateFactory();
        await SeedAdminAsync(factory);
        var accountId = await CreateSystemAccountAsync(factory);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var error = await registry.LeaveAsync(accountId, today, LeaveReason.Voluntary);
            Assert.Equal(MemberRuleCode.SystemAccount, error);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Null((await db.Members.FindAsync(accountId))!.LeftOn);
        }
    }

    [Fact]
    public async Task Service_RejoinAsync_RejectsSystemAccount()
    {
        using var factory = CreateFactory();
        var adminId = await SeedAdminAsync(factory);
        var accountId = await CreateSystemAccountAsync(factory);
        await DeactivateSystemAccountAsync(factory, accountId, adminId);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.RejoinAsync(accountId, today));
            Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.SystemAccount);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.NotNull((await db.Members.FindAsync(accountId))!.LeftOn);
        }
    }
}
