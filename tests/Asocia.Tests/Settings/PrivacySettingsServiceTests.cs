using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

// IPrivacySettingsService con SQLite real y datos inventados: candidatos del
// plazo, contador del menú, aviso propio y anonimización con confirmación.
public sealed class PrivacySettingsServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static async Task<(int Id, int Number)> AddMemberAsync(
        IServiceProvider services,
        string firstName,
        string lastName,
        DateOnly? leftOn,
        AppRole? role = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(firstName: firstName, lastName: lastName);
        member.LeftOn = leftOn;
        if (leftOn.HasValue)
        {
            member.LeaveReason = LeaveReason.Voluntary;
        }

        db.Members.Add(member);
        await db.SaveChangesAsync();
        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return (member.Id, member.MemberNumber!.Value);
    }

    private static async Task SetAnonymizeAfterYearsAsync(
        IServiceProvider services, int? years)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = years;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }

    [Fact]
    public async Task GetAsync_ListsOnlyMembersBeyondRetention_AndFlagsPendingCharges()
    {
        using var factory = CreateFactory();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var (oldId, oldNumber) = await AddMemberAsync(
            factory.Services, "Antiga", "Baixa Cas", today.AddYears(-3));
        await AddMemberAsync(
            factory.Services, "Recent", "Baixa Cas", today.AddYears(-1));
        await AddMemberAsync(
            factory.Services, "Just", "Avui", today.AddYears(-2));
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var type = TestData.FeeType();
            db.FeeTypes.Add(type);
            await db.SaveChangesAsync();
            db.FeeCharges.Add(TestData.FeeCharge(oldId, type.Id, amount: 30));
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

            var page = await service.GetAsync();

            Assert.True(page.RetentionConfigured);
            Assert.Equal(2, page.AnonymizeAfterYears);
            var candidate = Assert.Single(page.Candidates);
            Assert.Equal(oldId, candidate.MemberId);
            Assert.Equal(oldNumber, candidate.MemberNumber);
            Assert.Equal("Antiga Baixa Cas", candidate.FullName);
            Assert.True(candidate.HasPendingCharges);
            Assert.Equal(today.AddYears(-3), candidate.LeftOn);
        }
    }

    [Fact]
    public async Task GetAsync_WithRetentionDisabled_ReturnsNoCandidates()
    {
        using var factory = CreateFactory();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await AddMemberAsync(factory.Services, "Antiga", "Baixa Cas", today.AddYears(-3));
        await SetAnonymizeAfterYearsAsync(factory.Services, null);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

        var page = await service.GetAsync();
        Assert.False(page.RetentionConfigured);
        Assert.Empty(page.Candidates);
    }

    [Fact]
    public async Task GetCandidateCountAsync_MatchesTheList_AndIsNullWhenDisabled()
    {
        using var factory = CreateFactory();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await AddMemberAsync(factory.Services, "Antiga", "Baixa Cas", today.AddYears(-3));
        await AddMemberAsync(factory.Services, "Altra", "Baixa Cas", today.AddYears(-4));
        await AddMemberAsync(factory.Services, "Recent", "Baixa Cas", today.AddYears(-1));
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();
            Assert.Equal(2, await service.GetCandidateCountAsync());
            Assert.Equal((await service.GetAsync()).Candidates.Count, await service.GetCandidateCountAsync());
        }

        await SetAnonymizeAfterYearsAsync(factory.Services, 0);
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();
            Assert.Null(await service.GetCandidateCountAsync());
        }
    }

    [Fact]
    public async Task SaveNoticeAsync_TrimsAndStoresTheText()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

        await service.SaveNoticeAsync(new PrivacyNoticeCommand("  Aviso inventado.  "));

        Assert.Equal("Aviso inventado.", (await service.GetAsync()).PrivacyNotice);
    }

    [Fact]
    public async Task SaveNoticeAsync_TooLong_ThrowsNoticeTooLong()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();
        var tooLong = new string('a', PrivacyRules.NoticeMaxLength + 1);

        var error = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => service.SaveNoticeAsync(new PrivacyNoticeCommand(tooLong)));
        Assert.Equal(PrivacySettingsErrorCode.NoticeTooLong, error.Code);
    }

    [Fact]
    public async Task AnonymizeAsync_WrongConfirmation_ThrowsWithTheExpectedNumber()
    {
        using var factory = CreateFactory();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var (memberId, number) = await AddMemberAsync(
            factory.Services, "Antiga", "Baixa Cas", today.AddYears(-3));
        var (adminId, _) = await AddMemberAsync(
            factory.Services, "Ada", "Ministra", leftOn: null, role: AppRole.Admin);
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

        var error = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => service.AnonymizeAsync(new PrivacyAnonymizeCommand(memberId, adminId, "999")));

        Assert.Equal(PrivacySettingsErrorCode.ConfirmationMismatch, error.Code);
        Assert.Equal(number.ToString(), error.Expected);
    }

    [Fact]
    public async Task AnonymizeAsync_MissingMember_ThrowsMemberNotFound()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

        var error = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => service.AnonymizeAsync(new PrivacyAnonymizeCommand(999999, 1, "")));

        Assert.Equal(PrivacySettingsErrorCode.MemberNotFound, error.Code);
    }

    [Fact]
    public async Task AnonymizeAsync_AnonymizesTheFormerMember()
    {
        using var factory = CreateFactory();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var (memberId, number) = await AddMemberAsync(
            factory.Services, "Antiga", "Baixa Cas", today.AddYears(-3));
        var (adminId, _) = await AddMemberAsync(
            factory.Services, "Ada", "Ministra", leftOn: null, role: AppRole.Admin);
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();
            Assert.Equal(1, await service.AnonymizeAsync(
                new PrivacyAnonymizeCommand(memberId, adminId, number.ToString())));
        }

        using (var check = factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.Id == memberId);
            Assert.NotNull(member.AnonymizedAtUtc);
            Assert.Equal(MemberAnonymization.AnonymizedFirstName, member.FirstName);
        }
    }

    [Fact]
    public async Task AnonymizeAllAsync_RequiresTheCandidateCount_AndAnonymizesAll()
    {
        using var factory = CreateFactory();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        await AddMemberAsync(factory.Services, "Antiga", "Baixa Cas", today.AddYears(-3));
        await AddMemberAsync(factory.Services, "Altra", "Baixa Cas", today.AddYears(-4));
        var (adminId, _) = await AddMemberAsync(
            factory.Services, "Ada", "Ministra", leftOn: null, role: AppRole.Admin);
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

            var error = await Assert.ThrowsAsync<PrivacySettingsException>(
                () => service.AnonymizeAllAsync(new PrivacyAnonymizeAllCommand(adminId, "1")));
            Assert.Equal(PrivacySettingsErrorCode.ConfirmationMismatch, error.Code);
            Assert.Equal("2", error.Expected);

            Assert.Equal(2, await service.AnonymizeAllAsync(
                new PrivacyAnonymizeAllCommand(adminId, "2")));
        }

        using (var check = factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(2, await db.Members.CountAsync(m => m.AnonymizedAtUtc != null));
        }
    }

    [Fact]
    public async Task AnonymizeAllAsync_WithoutCandidates_ReturnsZeroWithoutConfirmation()
    {
        using var factory = CreateFactory();
        var (adminId, _) = await AddMemberAsync(
            factory.Services, "Ada", "Ministra", leftOn: null, role: AppRole.Admin);
        await SetAnonymizeAfterYearsAsync(factory.Services, 2);

        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();

        Assert.Equal(0, await service.AnonymizeAllAsync(
            new PrivacyAnonymizeAllCommand(adminId, "lo-que-sea")));
    }
}
