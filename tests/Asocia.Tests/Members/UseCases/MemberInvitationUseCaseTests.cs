using Asocia.Core.Members;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// MemberInvitationService de Core con repositorios falsos.
public sealed class MemberInvitationUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeInvitationEmail _email = new();
    private readonly FakeInvitationLink _link = new("https://asociacio.example.test");
    private readonly FakeTimeProvider _time = new();

    public MemberInvitationUseCaseTests() => _members = new(_unitOfWork);

    private MemberInvitationService CreateService() => new(_members, _email, _link, _unitOfWork, _time);

    [Fact]
    public async Task Invite_ActiveMember_EnqueuesAndMarksInvited()
    {
        var member = _members.AddMember(1);

        Assert.True(await CreateService().InviteAsync(1));

        Assert.Equal((1, "https://asociacio.example.test"), Assert.Single(_email.Sent));
        Assert.Equal(_time.GetUtcNow().UtcDateTime, member.InvitedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Invite_FormerMemberOrWithoutBaseUrl_DoesNothing()
    {
        _members.AddMember(1, active: false);
        _members.AddMember(2);

        Assert.False(await CreateService().InviteAsync(1));
        _link.BaseUrl = null;
        Assert.False(await CreateService().InviteAsync(2));

        Assert.Empty(_email.Sent);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Invite_SystemAccount_IsNotFound()
    {
        _members.AddMember(1, systemAccount: true);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => CreateService().InviteAsync(1));
    }

    [Fact]
    public async Task InviteNeverLoggedIn_SkipsThoseWhoLoggedIn()
    {
        _members.AddMember(1);
        _members.AddMember(2).LastLoginAtUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        _members.AddMember(3, active: false);
        _members.AddMember(4, systemAccount: true);

        Assert.Equal(1, await CreateService().InviteNeverLoggedInAsync());
        Assert.Equal(1, Assert.Single(_email.Sent).MemberId);
    }
}
