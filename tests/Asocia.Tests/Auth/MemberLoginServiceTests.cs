using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Auth;

// El caso de uso de Core que guarda el inicio de sesión, de punta a punta
// sobre SQLite: marca LastLoginAtUtc y devuelve los roles ordenados. La
// misma lógica con fakes en memoria está en
// Auth/UseCases/MemberLoginUseCaseTests. Datos inventados.
public sealed class MemberLoginServiceTests
{
    [Fact]
    public async Task RecordLogin_SavesLastLoginAndReturnsSortedRoles()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var now = new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);
        fixture.Time.SetUtcNow(now);
        var created = await AuthFixture.AddMemberAsync(fixture.Services, "entrada@example.org");
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.MemberRoles.AddRange(
                TestData.Role(created.Id, AppRole.Admin),
                TestData.Role(created.Id, AppRole.Treasurer),
                TestData.Role(created.Id, AppRole.President));
            await db.SaveChangesAsync();
        }

        IReadOnlyList<AppRole> roles;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.Id == created.Id);
            var logins = scope.ServiceProvider.GetRequiredService<IMemberLoginService>();
            roles = await logins.RecordLoginAsync(member);
        }

        Assert.Equal([AppRole.Treasurer, AppRole.President, AppRole.Admin], roles);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var saved = await db.Members.AsNoTracking().SingleAsync(m => m.Id == created.Id);
            Assert.Equal(now.UtcDateTime, saved.LastLoginAtUtc);

            var found = await scope.ServiceProvider.GetRequiredService<IMemberLoginService>()
                .FindAsync(created.Id);
            Assert.NotNull(found);
            Assert.Equal([AppRole.Treasurer, AppRole.President, AppRole.Admin], found.Roles);
        }
    }

    [Fact]
    public async Task Find_UnknownMember_ReturnsNull()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        using var scope = fixture.Services.CreateScope();

        var found = await scope.ServiceProvider.GetRequiredService<IMemberLoginService>()
            .FindAsync(987654);

        Assert.Null(found);
    }
}
