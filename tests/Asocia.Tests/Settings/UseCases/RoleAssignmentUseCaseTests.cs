using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Tests.Members.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Settings.UseCases;

// RoleAssignmentService de Core con repositorios falsos. La concurrencia
// real (BEGIN IMMEDIATE) la prueban LastAdminConcurrencyTests con SQLite.
public sealed class RoleAssignmentUseCaseTests
{
    private readonly FakeMemberRepository _members = new();
    private readonly FakeMemberRoleRepository _roles;
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeRoleQueries _queries = new();
    private readonly FakeTimeProvider _time = new();

    public RoleAssignmentUseCaseTests() => _roles = new(_members.Members);

    private RoleAssignmentService CreateService() => new(_roles, _members, _unitOfWork, _queries, _time);

    [Fact]
    public async Task SetRoles_ReplacesRolesInsideTransaction()
    {
        var member = _roles.AddMember(1, roles: [AppRole.Treasurer]);
        _roles.AddMember(2, roles: [AppRole.Admin]);

        var result = await CreateService().SetRolesAsync(
            1, [AppRole.Secretary, AppRole.Admin, AppRole.Secretary], byMemberId: 2);

        Assert.Equal(RoleAssignmentResult.Ok, result);
        Assert.Equal(
            [AppRole.Secretary, AppRole.Admin],
            member.Roles.Select(r => r.Role).OrderBy(r => r));
        Assert.NotEqual("sello-inicial", member.SecurityStamp);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, member.UpdatedAtUtc);

        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.RolesChanged, entry.Kind);
        Assert.Equal("Roles: Secretary, Admin", entry.Details);
        Assert.Equal(2, entry.ByMemberId);

        Assert.Equal(1, _unitOfWork.TransactionsBegun);
        Assert.Equal(1, _unitOfWork.SavesInsideTransaction);
        Assert.Equal(1, _unitOfWork.TransactionsCommitted);
        Assert.False(_unitOfWork.InTransaction);
    }

    [Fact]
    public async Task SetRoles_EmptyList_WritesDashInHistory()
    {
        _roles.AddMember(1, roles: [AppRole.Treasurer]);

        await CreateService().SetRolesAsync(1, [], byMemberId: null);

        Assert.Equal("Roles: -", Assert.Single(_members.History).Details);
    }

    [Fact]
    public async Task SetRoles_UnknownOrFormerMember_ReturnsNotFoundWithoutCommit()
    {
        _roles.AddMember(1, active: false);

        var result = await CreateService().SetRolesAsync(1, [AppRole.Admin], null);

        Assert.Equal(RoleAssignmentResult.MemberNotFound, result);
        Assert.Equal(
            RoleAssignmentResult.MemberNotFound,
            await CreateService().SetRolesAsync(999999, [AppRole.Admin], null));
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(0, _unitOfWork.TransactionsCommitted);
        Assert.False(_unitOfWork.InTransaction);
    }

    [Fact]
    public async Task SetRoles_RemovingLastActiveAdmin_ReturnsLastAdminAndChangesNothing()
    {
        var member = _roles.AddMember(1, roles: [AppRole.Admin]);
        _roles.AddMember(2, active: false, roles: [AppRole.Admin]);

        var result = await CreateService().SetRolesAsync(1, [AppRole.Treasurer], null);

        Assert.Equal(RoleAssignmentResult.LastAdmin, result);
        Assert.Equal([AppRole.Admin], member.Roles.Select(r => r.Role));
        Assert.Empty(_members.History);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(0, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task SetRoles_SystemAccount_OnlyAdminAllowed()
    {
        _roles.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);
        _roles.AddMember(2, roles: [AppRole.Admin]);

        var result = await CreateService().SetRolesAsync(1, [AppRole.Admin, AppRole.Treasurer], null);

        Assert.Equal(RoleAssignmentResult.SystemAccountOnlyAdmin, result);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task IsLastActiveAdmin_FollowsTheRule()
    {
        _roles.AddMember(1, roles: [AppRole.Admin]);
        _roles.AddMember(2, roles: [AppRole.Treasurer]);
        _roles.AddMember(3, active: false, roles: [AppRole.Admin]);
        var service = CreateService();

        Assert.True(await service.IsLastActiveAdminAsync(1));
        Assert.False(await service.IsLastActiveAdminAsync(2));

        _roles.AddMember(4, roles: [AppRole.Admin]);
        Assert.False(await service.IsLastActiveAdminAsync(1));
    }

    [Fact]
    public async Task Lists_AreDelegatedToTheQueryService()
    {
        var holder = new RoleHolderRow(1, 7, "Persona Inventada", null, true, false, false, false);
        var account = new SystemAccountRow(9, "Compte Tecnic", null, null, true, true);
        _queries.Holders = [holder];
        _queries.Accounts = [account];
        var service = CreateService();

        Assert.Equal([holder], await service.ListRoleHoldersAsync("inv"));
        Assert.Equal([account], await service.ListSystemAccountsAsync(9));
        Assert.Equal("inv", _queries.LastQuery);
        Assert.Equal(9, _queries.LastViewer);
    }
}
