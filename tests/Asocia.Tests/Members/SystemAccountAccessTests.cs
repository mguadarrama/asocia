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
