using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// SystemAccountManager (y su puerta de Ajustes, SystemAccountManagementService)
// con repositorios falsos. La concurrencia real la prueban
// LastAdminConcurrencyTests con SQLite.
public sealed class SystemAccountUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeMemberRoleRepository _roles;
    private readonly FakeTimeProvider _time = new();

    public SystemAccountUseCaseTests()
    {
        _members = new(_unitOfWork);
        _roles = new(_members.Members);
    }

    private SystemAccountManager CreateManager() => new(_members, _roles, _unitOfWork, _time);

    [Fact]
    public async Task Create_AddsAccountWithAdminRoleAndHistory()
    {
        var creation = await new SystemAccountManagementService(CreateManager())
            .CreateAccountAsync(" Tècnica ", " Tecnica@Example.Test ");

        Assert.Equal(SystemAccountError.None, creation.Error);
        var account = Assert.Single(_members.Members);
        Assert.Equal(account.Id, creation.MemberId);
        Assert.True(account.IsSystemAccount);
        Assert.Null(account.MemberNumber);
        Assert.Equal("Tècnica", account.FirstName);
        Assert.Equal("tecnica@example.test", account.Email);
        Assert.Equal(AppRole.Admin, Assert.Single(account.Roles).Role);
        Assert.Equal(MemberHistoryKind.Joined, Assert.Single(_members.History).Kind);
    }

    [Theory]
    [InlineData("", "a@example.test", SystemAccountError.NameRequired)]
    [InlineData("Nom", "", SystemAccountError.EmailRequired)]
    [InlineData("Nom", "no-es-un-email", SystemAccountError.InvalidEmail)]
    [InlineData("Nom", "usat@example.test", SystemAccountError.EmailTaken)]
    public async Task Create_InvalidInput_ReturnsCode(string name, string email, SystemAccountError expected)
    {
        _members.AddMember(1, email: "usat@example.test");

        var (account, error) = await CreateManager().CreateAsync(name, email);

        Assert.Null(account);
        Assert.Equal(expected, error);
        Assert.Single(_members.Members);
    }

    [Fact]
    public async Task Deactivate_RevokesLinksInsideTransaction()
    {
        var account = _members.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);
        _members.AddMember(2, roles: [AppRole.Admin]);

        var error = await CreateManager().SetActiveAsync(1, active: false, currentMemberId: 2);

        Assert.Equal(SystemAccountError.None, error);
        Assert.Equal(DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime), account.LeftOn);
        Assert.True(Assert.Single(_members.RevokedMagicLinks).InTransaction);
        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.Left, entry.Kind);
        Assert.Equal(2, entry.ByMemberId);
        Assert.Equal(1, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Deactivate_LastAdmin_IsRejected()
    {
        var account = _members.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);

        var error = await CreateManager().SetActiveAsync(1, active: false, currentMemberId: 99);

        Assert.Equal(SystemAccountError.LastAdmin, error);
        Assert.True(account.IsActive);
        Assert.Equal(0, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Activate_RestoresAdminRole()
    {
        var account = _members.AddMember(1, active: false, systemAccount: true);

        var error = await CreateManager().SetActiveAsync(1, active: true, currentMemberId: 2);

        Assert.Equal(SystemAccountError.None, error);
        Assert.True(account.IsActive);
        Assert.Equal(AppRole.Admin, Assert.Single(account.Roles).Role);
        Assert.Equal(MemberHistoryKind.Rejoined, Assert.Single(_members.History).Kind);
    }

    [Fact]
    public async Task Delete_WithLinkedData_IsRejected()
    {
        _members.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);
        _members.AddMember(2, roles: [AppRole.Admin]);
        _members.WithLinkedData.Add(1);

        Assert.Equal(SystemAccountError.HasLinkedData, await CreateManager().DeleteAsync(1, 2));
        Assert.Empty(_members.Removed);
    }

    // La única Admin activa no se borra aunque lo pida otra cuenta.
    [Fact]
    public async Task Delete_LastAdmin_IsRejected()
    {
        _members.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);

        Assert.Equal(SystemAccountError.LastAdmin, await CreateManager().DeleteAsync(1, int.MaxValue));
        Assert.Empty(_members.Removed);
        Assert.Equal(0, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Delete_WithoutData_RemovesAccount()
    {
        _members.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);
        _members.AddMember(2, roles: [AppRole.Admin]);

        Assert.Equal(
            SystemAccountError.None,
            await new SystemAccountManagementService(CreateManager()).DeleteAsync(1, 2));
        Assert.Equal(1, Assert.Single(_members.Removed).Id);
        Assert.Equal(1, _unitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task Convert_AdminWithoutData_BecomesSystemAccount()
    {
        var member = _members.AddMember(1, number: 3, roles: [AppRole.Admin, AppRole.Treasurer]);
        member.RecurringFeeTypeId = 4;
        member.RecurringFeeAmount = 10m;

        Assert.True(await CreateManager().CanConvertAsync(1));
        var error = await CreateManager().ConvertAsync(1);

        Assert.Equal(SystemAccountError.None, error);
        Assert.True(member.IsSystemAccount);
        Assert.Null(member.MemberNumber);
        Assert.Null(member.RecurringFeeTypeId);
        Assert.Equal(AppRole.Admin, Assert.Single(member.Roles).Role);
        Assert.Equal([1], _members.DeletedPayerAliases);
        Assert.Equal("Cuenta técnica", Assert.Single(_members.History).Details);
    }

    [Fact]
    public async Task Convert_MemberWithData_IsRejected()
    {
        _members.AddMember(1, roles: [AppRole.Admin]);
        _members.WithMemberData.Add(1);

        Assert.False(await CreateManager().CanConvertAsync(1));
        Assert.Equal(SystemAccountError.MemberHasData, await CreateManager().ConvertAsync(1));
    }
}
