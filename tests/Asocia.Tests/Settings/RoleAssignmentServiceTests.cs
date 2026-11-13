using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

// La regla de asignación de roles (último administrador, SecurityStamp e
// historial) se prueba aquí, contra el servicio y sin interfaz.
public sealed class RoleAssignmentServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static async Task<int> AddMemberAsync(
        IServiceProvider services,
        AppRole[]? roles = null,
        string firstName = "Marta",
        string lastName = "Puig Soler")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(firstName: firstName, lastName: lastName);
        db.Members.Add(member);
        await db.SaveChangesAsync();
        foreach (var role in roles ?? [])
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role));
        }

        await db.SaveChangesAsync();
        return member.Id;
    }

    [Fact]
    public async Task SetRoles_NewRole_Ok_UpdatesStampAndHistory()
    {
        using var factory = CreateFactory();
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        var martaId = await AddMemberAsync(factory.Services);

        string stampBefore;
        using (var scope = factory.Services.CreateScope())
        {
            stampBefore = (await scope.ServiceProvider.GetRequiredService<AsociaDbContext>().Members.FindAsync(martaId))!.SecurityStamp;
        }

        RoleAssignmentResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            result = await service.SetRolesAsync(martaId, [AppRole.Treasurer], adminId);
        }

        Assert.Equal(RoleAssignmentResult.Ok, result);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var marta = (await db.Members.FindAsync(martaId))!;
            Assert.NotEqual(stampBefore, marta.SecurityStamp);
            Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == martaId && r.Role == AppRole.Treasurer));
            var entry = await db.MemberHistoryEntries
                .Where(e => e.MemberId == martaId && e.Kind == MemberHistoryKind.RolesChanged)
                .SingleOrDefaultAsync();
            Assert.NotNull(entry);
            Assert.Equal(adminId, entry.ByMemberId);
            Assert.Equal(factory.Time.GetUtcNow().UtcDateTime, entry.OccurredAtUtc);
        }
    }

    [Fact]
    public async Task SetRoles_RemovesUnlistedRoles_AndIsIdempotent()
    {
        using var factory = CreateFactory();
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        var martaId = await AddMemberAsync(factory.Services, [AppRole.Treasurer, AppRole.Secretary]);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            Assert.Equal(RoleAssignmentResult.Ok, await service.SetRolesAsync(martaId, [AppRole.Treasurer], adminId));
            Assert.Equal(RoleAssignmentResult.Ok, await service.SetRolesAsync(martaId, [AppRole.Treasurer], adminId));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == martaId && r.Role == AppRole.Treasurer));
            Assert.False(await db.MemberRoles.AnyAsync(r => r.MemberId == martaId && r.Role == AppRole.Secretary));
            Assert.Equal(1, await db.MemberRoles.CountAsync(r => r.MemberId == martaId));
        }
    }

    [Fact]
    public async Task SetRoles_UnknownOrInactiveMember_ReturnsMemberNotFound()
    {
        using var factory = CreateFactory();
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin]);
        var inactiveId = await AddMemberAsync(factory.Services);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(inactiveId))!.LeftOn = new DateOnly(2027, 2, 1);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            Assert.Equal(RoleAssignmentResult.MemberNotFound, await service.SetRolesAsync(999999, [AppRole.Admin], adminId));
            Assert.Equal(RoleAssignmentResult.MemberNotFound, await service.SetRolesAsync(inactiveId, [AppRole.Admin], adminId));
        }
    }

    [Fact]
    public async Task SetRoles_RemoveLastAdmin_ReturnsLastAdmin_AndChangesNothing()
    {
        using var factory = CreateFactory();
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin]);

        RoleAssignmentResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            result = await service.SetRolesAsync(adminId, [], adminId);
        }

        Assert.Equal(RoleAssignmentResult.LastAdmin, result);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == adminId && r.Role == AppRole.Admin));
            Assert.False(await db.MemberHistoryEntries.AnyAsync(e => e.MemberId == adminId && e.Kind == MemberHistoryKind.RolesChanged));
        }
    }

    [Fact]
    public async Task SetRoles_RemoveAdminWhenAnotherExists_Ok()
    {
        using var factory = CreateFactory();
        var adminId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        var secondId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Anna", "Roig Ferrer");

        RoleAssignmentResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            result = await service.SetRolesAsync(secondId, [AppRole.Secretary], adminId);
        }

        Assert.Equal(RoleAssignmentResult.Ok, result);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False(await db.MemberRoles.AnyAsync(r => r.MemberId == secondId && r.Role == AppRole.Admin));
            Assert.True(await db.MemberRoles.AnyAsync(r => r.MemberId == secondId && r.Role == AppRole.Secretary));
        }
    }

    [Theory]
    [InlineData(new AppRole[0], false)]
    [InlineData(new[] { AppRole.Treasurer }, false)]
    [InlineData(new[] { AppRole.Admin }, true)]
    public async Task IsLastActiveAdminAsync_SoleAdmin_ReturnsTrue(AppRole[] roles, bool expected)
    {
        using var factory = CreateFactory();
        var memberId = await AddMemberAsync(factory.Services, roles);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
        Assert.Equal(expected, await service.IsLastActiveAdminAsync(memberId));
    }

    [Fact]
    public async Task IsLastActiveAdminAsync_WithTwoAdmins_ReturnsFalse()
    {
        using var factory = CreateFactory();
        var firstId = await AddMemberAsync(factory.Services, [AppRole.Admin], "Jordi", "Vidal Rius");
        await AddMemberAsync(factory.Services, [AppRole.Admin], "Anna", "Roig Ferrer");

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
        Assert.False(await service.IsLastActiveAdminAsync(firstId));
    }
}
