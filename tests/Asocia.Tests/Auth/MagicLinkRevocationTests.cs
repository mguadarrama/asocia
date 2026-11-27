using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Auth;

// Tarea 058: un enlace mágico pendiente no sobrevive a la baja. Si el socio
// se reingresa antes de que caduque, el enlace viejo no puede volver a
// valer; igual al desactivar y reactivar una cuenta técnica.
public sealed class MagicLinkRevocationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static async Task<string> IssueAsync(IServiceProvider services, string email)
    {
        using var scope = services.CreateScope();
        var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
        var issued = await magic.IssueAsync(email);
        Assert.Equal(MagicLinkRequestOutcome.Sent, issued.Outcome);
        return issued.Token!;
    }

    private static async Task<bool> ValidateAsync(IServiceProvider services, string token)
    {
        using var scope = services.CreateScope();
        var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
        return (await magic.ValidateAsync(token)).IsValid;
    }

    private static async Task<int> CreateSystemAccountAsync(
        AsociaWebFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var (account, error) = await SystemAccountService.CreateAsync(
            db, factory.Time, "Tecnic Inventat", email);
        Assert.Equal(SystemAccountError.None, error);
        return account!.Id;
    }

    [Fact]
    public async Task PendingLink_AfterLeaveAndRejoin_IsNoLongerValid()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 501,
            firstName: "Socia", lastName: "De Baixa");
        var token = await IssueAsync(factory.Services, "socia@example.org");
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            Assert.Null(await registry.LeaveAsync(memberId, today, LeaveReason.Voluntary));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            await registry.RejoinAsync(memberId, today);
        }

        Assert.False(
            await ValidateAsync(factory.Services, token),
            "El enlace pedido antes de la baja vuelve a valer tras el reingreso.");
    }

    [Fact]
    public async Task NewLink_AfterRejoin_IsValid()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 502,
            firstName: "Socia", lastName: "De Baixa");
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            Assert.Null(await registry.LeaveAsync(memberId, today, LeaveReason.Voluntary));
            await registry.RejoinAsync(memberId, today);
        }

        var token = await IssueAsync(factory.Services, "socia@example.org");
        Assert.True(await ValidateAsync(factory.Services, token));
    }

    [Fact]
    public async Task PendingLink_AfterDeactivatingAndReactivatingSystemAccount_IsNoLongerValid()
    {
        using var factory = CreateFactory();
        _ = factory.CreateClient();
        int actorId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var actor = TestData.Member(email: "actor@example.org");
            db.Members.Add(actor);
            await db.SaveChangesAsync();
            actorId = actor.Id;

            var admin = TestData.Member(email: "admin@example.org");
            db.Members.Add(admin);
            await db.SaveChangesAsync();
            db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
            await db.SaveChangesAsync();
        }

        var accountId = await CreateSystemAccountAsync(factory, "tecnic@example.org");
        var token = await IssueAsync(factory.Services, "tecnic@example.org");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                SystemAccountError.None,
                await SystemAccountService.SetActiveAsync(
                    db, factory.Time, accountId, active: false, currentMemberId: actorId));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                SystemAccountError.None,
                await SystemAccountService.SetActiveAsync(
                    db, factory.Time, accountId, active: true, currentMemberId: actorId));
        }

        Assert.False(
            await ValidateAsync(factory.Services, token),
            "El enlace pedido antes de desactivar la cuenta vuelve a valer al reactivarla.");
    }
}
