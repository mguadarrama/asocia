using Asocia.Core.Common;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// MemberRegistryService de Core con repositorios falsos. Los tests de
// integración (MemberRegistryServiceTests, MemberLeaveDateTests…) prueban
// lo mismo contra SQLite.
public sealed class MemberRegistryUseCaseTests
{
    private static readonly DateOnly Today = new(2027, 4, 1);

    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeMemberRoleRepository _roles;
    private readonly FakeAssociationClock _clock = new(Today);
    private readonly FakeRoleAssignment _roleAssignment;
    private readonly FakeMemberFeeMaintenance _fees;
    private readonly FakeEmailChangeNotifier _notifier = new();
    private readonly FakeTimeProvider _time = new();

    public MemberRegistryUseCaseTests()
    {
        _members = new(_unitOfWork);
        _roles = new(_members.Members);
        _roleAssignment = new(_unitOfWork);
        _fees = new(_unitOfWork);
        _clock.UnitOfWork = _unitOfWork;
    }

    private MemberRegistryService CreateService() =>
        new(
            _members,
            _unitOfWork,
            _time,
            _clock,
            _roleAssignment,
            _fees,
            _notifier,
            new SystemAccountManager(_members, _roles, _unitOfWork, _time));

    private static Member NewMember(int number, string email) => new()
    {
        MemberNumber = number,
        FirstName = "Nom",
        LastName = "Inventat",
        Email = email,
        JoinedOn = new DateOnly(2027, 1, 10),
    };

    [Fact]
    public async Task Create_AddsMemberWithStampAndJoinedHistory()
    {
        var member = await CreateService().CreateAsync(NewMember(7, "NOU@Example.Test "));

        Assert.Contains(member, _members.Members);
        Assert.Equal("nou@example.test", member.Email);
        Assert.False(string.IsNullOrEmpty(member.SecurityStamp));
        Assert.Equal(_time.GetUtcNow().UtcDateTime, member.CreatedAtUtc);
        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.Joined, entry.Kind);
        Assert.Equal(member.Id, entry.MemberId);
    }

    [Fact]
    public async Task Create_EmailAndNumberTaken_ThrowsBothCodes()
    {
        _members.AddMember(1, number: 7, email: "usat@example.test");

        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().CreateAsync(NewMember(7, "usat@example.test")));

        Assert.Contains(error.Violations, v => v.Code == MemberRuleCode.EmailTaken);
        Assert.Contains(error.Violations, v => v.Code == MemberRuleCode.NumberTaken);
        Assert.Single(_members.Members);
    }

    [Fact]
    public async Task Create_DatabaseRejectsSave_ThrowsAlreadyExists()
    {
        _unitOfWork.FailOnSave = new UniqueConstraintException();

        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().CreateAsync(NewMember(8, "nou@example.test")));

        Assert.Equal(MemberRuleCode.AlreadyExists, Assert.Single(error.Violations).Code);
        Assert.Empty(_members.History);
    }

    [Fact]
    public async Task Update_EmailChange_RevokesLinksRenewsStampAndNotifiesRoleHolder()
    {
        var member = _members.AddMember(1, email: "abans@example.test", roles: [AppRole.Treasurer]);
        var values = NewMember(1, "despres@example.test");

        var changed = await CreateService().UpdateAsync(1, values, actorIsBoard: true, byMemberId: 2);

        Assert.Contains(nameof(Member.Email), changed);
        Assert.NotEqual("sello-inicial", member.SecurityStamp);
        Assert.Equal(1, Assert.Single(_members.RevokedMagicLinks).MemberId);
        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.DataChanged, entry.Kind);
        Assert.Equal(2, entry.ByMemberId);
        Assert.Equal((1, "abans@example.test"), Assert.Single(_notifier.Notified));
    }

    [Fact]
    public async Task Update_EmailOfRoleHolderByNonBoard_IsRejected()
    {
        _members.AddMember(1, email: "abans@example.test", roles: [AppRole.Admin]);

        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().UpdateAsync(1, NewMember(1, "altre@example.test")));

        Assert.Contains(error.Violations, v => v.Code == MemberRuleCode.EmailRequiresBoard);
        Assert.Empty(_members.RevokedMagicLinks);
    }

    [Fact]
    public async Task Leave_ChecksLastAdminAndWritesEverythingInsideTheTransaction()
    {
        var member = _members.AddMember(1, roles: [AppRole.Secretary]);

        var result = await CreateService().LeaveAsync(1, new DateOnly(2027, 3, 15), LeaveReason.Voluntary);

        Assert.Null(result);
        Assert.Equal(new DateOnly(2027, 3, 15), member.LeftOn);
        Assert.Empty(member.Roles);
        Assert.Equal((1, true), Assert.Single(_roleAssignment.LastAdminChecks));
        Assert.True(Assert.Single(_members.RevokedMagicLinks).InTransaction);
        Assert.Equal((1, new DateOnly(2027, 3, 15), true), Assert.Single(_fees.Cancelled));
        Assert.Equal(
            [MemberHistoryKind.Left, MemberHistoryKind.RolesChanged],
            _members.History.Select(h => h.Kind));
        Assert.Equal("Roles: -", _members.History[1].Details);

        // «Hoy» se pide antes de abrir la transacción.
        Assert.Equal(1, _clock.Calls);
        Assert.False(_clock.CalledInsideTransaction);
        Assert.Equal(1, _unitOfWork.TransactionsCommitted);
        Assert.Equal(1, _unitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task Leave_LastActiveAdmin_ReturnsCodeWithoutWriting()
    {
        var member = _members.AddMember(1, roles: [AppRole.Admin]);
        _roleAssignment.LastAdmins.Add(1);

        var result = await CreateService().LeaveAsync(1, Today, LeaveReason.Voluntary);

        Assert.Equal(MemberRuleCode.LastActiveAdmin, result);
        Assert.Null(member.LeftOn);
        Assert.Empty(_fees.Cancelled);
        Assert.Equal(0, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Leave_SystemAccount_ReturnsCode()
    {
        _members.AddMember(1, systemAccount: true, roles: [AppRole.Admin]);

        Assert.Equal(
            MemberRuleCode.SystemAccount,
            await CreateService().LeaveAsync(1, Today, LeaveReason.Voluntary));
    }

    [Fact]
    public async Task UpdateLeave_CancelsAndReactivatesWithNewDatesInsideTransaction()
    {
        var member = _members.AddMember(1, active: false, joinedOn: new DateOnly(2020, 1, 15));

        await CreateService().UpdateLeaveAsync(1, new DateOnly(2026, 6, 30), LeaveReason.UnpaidFees);

        Assert.Equal(new DateOnly(2026, 6, 30), member.LeftOn);
        Assert.Equal((1, new DateOnly(2026, 6, 30), true), Assert.Single(_fees.Cancelled));
        Assert.Equal(
            (1, new DateOnly(2020, 1, 15), (DateOnly?)new DateOnly(2026, 6, 30), true),
            Assert.Single(_fees.Reactivated));
        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.LeaveUpdated, entry.Kind);
        Assert.Equal("2026-01-01 → 2026-06-30; UnpaidFees", entry.Details);
        Assert.Equal(1, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Rejoin_ReactivatesMonthsAndRemovesRoles()
    {
        var member = _members.AddMember(1, active: false, roles: [AppRole.Treasurer]);

        await CreateService().RejoinAsync(1, new DateOnly(2027, 2, 1));

        Assert.Null(member.LeftOn);
        Assert.Null(member.LeaveReason);
        Assert.Equal(new DateOnly(2027, 2, 1), member.JoinedOn);
        Assert.Empty(member.Roles);
        Assert.Equal((1, new DateOnly(2027, 2, 1), (DateOnly?)null, false), Assert.Single(_fees.Reactivated));
        Assert.Equal(
            [MemberHistoryKind.RolesChanged, MemberHistoryKind.Rejoined],
            _members.History.Select(h => h.Kind));
    }

    [Fact]
    public async Task Rejoin_InFuture_IsRejected()
    {
        _members.AddMember(1, active: false);

        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().RejoinAsync(1, Today.AddDays(1)));

        Assert.Equal(MemberRuleCode.JoinedInFuture, Assert.Single(error.Violations).Code);
        Assert.Empty(_fees.Reactivated);
    }

    [Fact]
    public async Task PreviewImport_FlagsTakenNumbersAndSystemAccountEmails()
    {
        _members.AddMember(1, number: 5, email: "soci@example.test");
        _members.AddMember(2, email: "tecnica@example.test", systemAccount: true);
        const string csv =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn\n"
            + "5;Ana;Inventada;nova@example.test;;;\n"
            + "6;Pau;Inventat;tecnica@example.test;;;\n"
            + "7;Rita;Inventada;rita@example.test;;;2026-05-01\n";

        var preview = await CreateService().PreviewImportAsync(csv);

        var valid = Assert.Single(preview.ValidRows);
        Assert.Equal(7, valid.MemberNumber);
        Assert.Equal(2, preview.ErrorRows.Count);
        Assert.Contains(preview.ErrorRows, r => r.Violations.Any(v => v.Code == MemberRuleCode.NumberTaken));
        Assert.Contains(
            preview.ErrorRows,
            r => r.Violations.Any(v => v.Code == MemberRuleCode.EmailBelongsToSystemAccount));
    }

    [Fact]
    public async Task CommitImport_AddsMembersWithHistoryInOneTransaction()
    {
        var preview = new MemberImportPreview(
            [
                new MemberImportRow(2, 10, "Ana", "Inventada", "ana@example.test", null, null, Today, null, null, null),
                new MemberImportRow(3, 11, "Pau", "Inventat", "pau@example.test", null, null, Today, null, null, null),
            ],
            [],
            []);

        var count = await CreateService().CommitImportAsync(preview);

        Assert.Equal(2, count);
        Assert.Equal(2, _members.Members.Count);
        Assert.All(_members.History, h => Assert.Equal(MemberHistoryKind.Joined, h.Kind));
        Assert.Equal(2, _unitOfWork.SavesInsideTransaction);
        Assert.Equal(1, _unitOfWork.TransactionsCommitted);
    }
}
