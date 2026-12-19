using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Comandos de IMemberRegistryService e IMemberAnonymizer (tarea 210): las
// páginas llaman una vez y el servicio hace el trabajo y valida. SQLite real.
public sealed class MemberRegistryCommandTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    [Fact]
    public async Task ConvertToSystemAccount_OnlyForAdminWithoutData()
    {
        using var factory = CreateFactory();
        var admin = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "admin@example.org", number: 411,
            roles: AppRole.Admin);
        var plain = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 412);

        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        Assert.True(await registry.CanConvertToSystemAccountAsync(admin));
        Assert.False(await registry.CanConvertToSystemAccountAsync(plain));

        Assert.Equal(
            SystemAccountError.NotAdmin,
            await registry.ConvertToSystemAccountAsync(plain));
        Assert.Equal(
            SystemAccountError.None,
            await registry.ConvertToSystemAccountAsync(admin));

        using var checkScope = factory.Services.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.Members.SingleAsync(m => m.Id == admin);
        Assert.True(stored.IsSystemAccount);
        Assert.Null(stored.MemberNumber);
    }

    [Fact]
    public async Task AnonymizeCommand_CorrectNumber_Anonymizes()
    {
        using var factory = CreateFactory();
        var seed = await SeedAnonymizationAsync(factory);

        using var scope = factory.Services.CreateScope();
        var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();

        await anonymizer.AnonymizeAsync(new MemberAnonymizationCommand(
            seed.MemberId, seed.AdminId, AtMemberRequest: true, Confirmation: "501"));

        using var checkScope = factory.Services.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
        Assert.NotNull(stored.AnonymizedAtUtc);
        Assert.Equal(Asocia.Core.Members.MemberAnonymization.AnonymizedFirstName, stored.FirstName);
        Assert.Null(stored.Phone);
    }

    private sealed record AnonymizationSeed(int MemberId, int AdminId);

    private static async Task<AnonymizationSeed> SeedAnonymizationAsync(
        AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var admin = TestData.Member(
            email: "admin@example.org", firstName: "Ada", lastName: "Ministra");
        admin.MemberNumber = 500;
        var member = TestData.Member(
            email: "baixa@example.org", firstName: "Jordi", lastName: "Vila Roca",
            joinedOn: today.AddYears(-5));
        member.MemberNumber = 501;
        member.Phone = "600111222";
        member.LeftOn = today.AddDays(-10);
        member.LeaveReason = LeaveReason.Voluntary;

        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
        await db.SaveChangesAsync();

        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = 5;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();

        return new AnonymizationSeed(member.Id, admin.Id);
    }
}
