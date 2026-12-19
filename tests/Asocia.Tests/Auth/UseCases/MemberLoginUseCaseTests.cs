using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Tests.Members.UseCases;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Auth.UseCases;

// MemberLoginService (Core) con repositorios falsos: marca LastLoginAtUtc
// con la hora del TimeProvider, guarda una sola vez y devuelve los roles
// ordenados. El mismo recorrido sobre SQLite real está en
// Auth/MemberLoginServiceTests.
public sealed class MemberLoginUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeTimeProvider _time = new();

    public MemberLoginUseCaseTests()
    {
        _members = new(_unitOfWork);
    }

    private MemberLoginService Create() => new(_members, _unitOfWork, _time);

    [Fact]
    public async Task RecordLogin_MarksLastLoginAtUtcWithTimeProviderTimeAndSaves()
    {
        var now = new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);
        _time.SetUtcNow(now);
        var member = _members.AddMember(1);

        await Create().RecordLoginAsync(member);

        Assert.Equal(now.UtcDateTime, member.LastLoginAtUtc);
        Assert.Equal(now.UtcDateTime, _members.Members.Single().LastLoginAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RecordLogin_ReturnsRolesSorted()
    {
        var member = _members.AddMember(
            1, roles: [AppRole.Admin, AppRole.President, AppRole.Treasurer]);

        var roles = await Create().RecordLoginAsync(member);

        Assert.Equal([AppRole.Treasurer, AppRole.President, AppRole.Admin], roles);
    }

    [Fact]
    public async Task RecordLogin_DifferentInstance_UpdatesBothInstances()
    {
        var now = new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);
        _time.SetUtcNow(now);
        var stored = _members.AddMember(1, roles: [AppRole.Secretary]);
        var detached = new Member { Id = stored.Id };

        var roles = await Create().RecordLoginAsync(detached);

        Assert.Equal([AppRole.Secretary], roles);
        Assert.Equal(now.UtcDateTime, stored.LastLoginAtUtc);
        Assert.Equal(now.UtcDateTime, detached.LastLoginAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task RecordLogin_UnknownMember_ReturnsEmptyAndSavesNothing()
    {
        var detached = new Member { Id = 987654 };

        var roles = await Create().RecordLoginAsync(detached);

        Assert.Empty(roles);
        Assert.Null(detached.LastLoginAtUtc);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Empty(_members.Members);
    }

    [Fact]
    public async Task Find_UnknownMember_ReturnsNull()
    {
        var found = await Create().FindAsync(987654);

        Assert.Null(found);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Find_ReturnsMemberWithRolesSorted()
    {
        var member = _members.AddMember(
            1, roles: [AppRole.Admin, AppRole.Secretary, AppRole.Treasurer]);

        var found = await Create().FindAsync(member.Id);

        Assert.NotNull(found);
        Assert.Equal(member.Id, found.Member.Id);
        Assert.Equal([AppRole.Treasurer, AppRole.Secretary, AppRole.Admin], found.Roles);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }
}
