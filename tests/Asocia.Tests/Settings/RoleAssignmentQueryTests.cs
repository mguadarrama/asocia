using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

// Consultas de roles y cuentas técnicas de IRoleAssignmentService, con
// SQLite real y datos inventados.
public sealed class RoleAssignmentQueryTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static async Task<int> AddMemberAsync(
        IServiceProvider services,
        string firstName,
        string lastName,
        params AppRole[] roles)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(firstName: firstName, lastName: lastName);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        foreach (var role in roles)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role));
        }

        await db.SaveChangesAsync();
        return member.Id;
    }

    private static async Task<int> AddSystemAccountAsync(
        IServiceProvider services, string name, string email)
    {
        using var scope = services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ISystemAccountManagementService>();
        var error = await service.CreateAsync(name, email);
        Assert.Equal(SystemAccountError.None, error);

        using var check = services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return (await db.Members.SingleAsync(m => m.Email == email)).Id;
    }

    [Fact]
    public async Task ListRoleHoldersAsync_WithoutQuery_ReturnsOnlyRoleHolders_OrderedByLastName()
    {
        using var factory = CreateFactory();
        await AddMemberAsync(factory.Services, "Jordi", "Vidal Rius", AppRole.Admin);
        await AddMemberAsync(factory.Services, "Marta", "Puig Soler", AppRole.Treasurer);
        await AddMemberAsync(factory.Services, "Pau", "Sans Vila");
        await AddSystemAccountAsync(factory.Services, "Tecnic Inventat", "tecnic@example.org");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();

        var rows = await service.ListRoleHoldersAsync(null);

        Assert.Equal(["Marta Puig Soler", "Jordi Vidal Rius"], rows.Select(r => r.FullName));
        Assert.True(rows[0].Treasurer);
        Assert.False(rows[0].Admin);
        Assert.True(rows[1].Admin);
        Assert.DoesNotContain(rows, r => r.FullName.Contains("Tecnic", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListRoleHoldersAsync_Search_MatchesNameEmailAndNumber()
    {
        using var factory = CreateFactory();
        await AddMemberAsync(factory.Services, "Jordi", "Vidal Rius", AppRole.Admin);
        var martaId = await AddMemberAsync(factory.Services, "Marta", "Puig Soler", AppRole.Treasurer);
        await AddMemberAsync(factory.Services, "Pau", "Sans Vila");

        int martaNumber;
        string martaEmail;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var marta = (await db.Members.FindAsync(martaId))!;
            martaNumber = marta.MemberNumber!.Value;
            martaEmail = marta.Email!;
        }

        using var serviceScope = factory.Services.CreateScope();
        var service = serviceScope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();

        var byName = await service.ListRoleHoldersAsync("sans");
        Assert.Equal(["Pau Sans Vila"], byName.Select(r => r.FullName));

        var byPartialName = await service.ListRoleHoldersAsync("MARTA");
        Assert.Equal(["Marta Puig Soler"], byPartialName.Select(r => r.FullName));

        var byNumber = await service.ListRoleHoldersAsync(martaNumber.ToString());
        Assert.Equal(["Marta Puig Soler"], byNumber.Select(r => r.FullName));

        var byEmail = await service.ListRoleHoldersAsync(martaEmail);
        Assert.Equal(["Marta Puig Soler"], byEmail.Select(r => r.FullName));

        Assert.Empty(await service.ListRoleHoldersAsync("nadie-inexistente"));
    }

    [Fact]
    public async Task ListSystemAccountsAsync_ReturnsOnlySystemAccounts_AndMarksSelf()
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, "Jordi", "Vidal Rius", AppRole.Admin);
        var firstId = await AddSystemAccountAsync(factory.Services, "Tecnic B", "tecnic.b@example.org");
        await AddSystemAccountAsync(factory.Services, "Tecnic A", "tecnic.a@example.org");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();

        var rows = await service.ListSystemAccountsAsync(firstId);

        Assert.Equal(["Tecnic A", "Tecnic B"], rows.Select(r => r.FullName));
        Assert.True(rows.Single(r => r.MemberId == firstId).IsSelf);
        Assert.DoesNotContain(rows, r => r.MemberId == memberId);
        Assert.All(rows, r => Assert.True(r.IsActive));
    }

    [Fact]
    public async Task SetRoles_SystemAccountWithChair_ReturnsSystemAccountOnlyAdmin()
    {
        using var factory = CreateFactory();
        var adminId = await AddMemberAsync(factory.Services, "Jordi", "Vidal Rius", AppRole.Admin);
        var accountId = await AddSystemAccountAsync(
            factory.Services, "Tecnic Inventat", "tecnic@example.org");

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            Assert.Equal(
                RoleAssignmentResult.SystemAccountOnlyAdmin,
                await service.SetRolesAsync(accountId, [AppRole.Treasurer], adminId));
            Assert.Equal(
                RoleAssignmentResult.SystemAccountOnlyAdmin,
                await service.SetRolesAsync(accountId, [], adminId));
        }

        using (var check = factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.MemberRoles.AnyAsync(
                r => r.MemberId == accountId && r.Role == AppRole.Admin));
            Assert.False(await db.MemberRoles.AnyAsync(
                r => r.MemberId == accountId && r.Role != AppRole.Admin));
        }
    }
}
