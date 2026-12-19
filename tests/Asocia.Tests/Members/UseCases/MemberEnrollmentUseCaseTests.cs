using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Tests.Fees.UseCases;
using Asocia.Core.Settings;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// MemberEnrollmentService de Core: el registro de verdad (con fakes) más
// cuotas e invitaciones falsas.
public sealed class MemberEnrollmentUseCaseTests
{
    private static readonly DateOnly Today = new(2027, 4, 1);

    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeFeeChargeRepository _charges;
    private readonly FakeFeeTypeRepository _feeTypes = new();
    private readonly FakeAssociationClock _clock = new(Today);
    private readonly FakeRecurringFeeService _recurring = new();
    private readonly FakeInvitationService _invitations = new();
    private readonly FakeTimeProvider _time = new();

    public MemberEnrollmentUseCaseTests()
    {
        _members = new(_unitOfWork);
        _charges = new(_unitOfWork);
        _feeTypes.AddType(3, FeeKind.Periodic, FeePeriod.Monthly);
    }

    private MemberEnrollmentService CreateService()
    {
        var registry = new MemberRegistryService(
            _members,
            _unitOfWork,
            _time,
            _clock,
            new FakeRoleAssignment(_unitOfWork),
            _charges,
            new FakeEmailChangeNotifier(),
            new SystemAccountManager(_members, new FakeMemberRoleRepository(_members.Members), _unitOfWork, _time));
        return new(_members, _unitOfWork, _clock, _feeTypes, registry, _recurring, _invitations);
    }

    private static Member Values(string email, int? feeTypeId = null, decimal? amount = null) => new()
    {
        MemberNumber = 12,
        FirstName = "Nom",
        LastName = "Inventat",
        Email = email,
        JoinedOn = new DateOnly(2027, 1, 10),
        RecurringFeeTypeId = feeTypeId,
        RecurringFeeAmount = amount,
    };

    [Fact]
    public async Task Register_WithMonthlyFeeAndInvitation_GeneratesMonthsAndInvites()
    {
        var member = await CreateService().RegisterAsync(
            new MemberRegistrationCommand(Values("nou@example.test", feeTypeId: 3), SendInvitation: true));

        Assert.Equal([Today], _recurring.EnsureCalls);
        Assert.Equal([member.Id], _invitations.Invited);
    }

    [Theory]
    [InlineData(9, null, MemberRuleCode.RecurringFeeTypeInvalid)]
    [InlineData(3, -1.0, MemberRuleCode.RecurringFeeAmountPositive)]
    [InlineData(3, 1.234, MemberRuleCode.RecurringFeeAmountDecimals)]
    public async Task Register_InvalidMonthlyFee_IsRejectedBeforeSaving(
        int feeTypeId, double? amount, MemberRuleCode expected)
    {
        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().RegisterAsync(new MemberRegistrationCommand(
                Values("nou@example.test", feeTypeId, (decimal?)amount), SendInvitation: false)));

        Assert.Equal(expected, Assert.Single(error.Violations).Code);
        Assert.Empty(_members.Members);
    }

    [Fact]
    public async Task UpdateRegistration_FeeChangeAndNewEmail_SavesFeeAndInvites()
    {
        var member = _members.AddMember(12, number: 12, email: "abans@example.test");

        await CreateService().UpdateRegistrationAsync(new MemberUpdateCommand(
            12, Values("despres@example.test", feeTypeId: 3, amount: 15m), SendInvitation: true, ActorIsBoard: true));

        Assert.Equal(3, member.RecurringFeeTypeId);
        Assert.Equal(15m, member.RecurringFeeAmount);
        Assert.Equal([Today], _recurring.EnsureCalls);
        Assert.Equal([12], _invitations.Invited);
    }

    [Fact]
    public async Task UpdateRegistration_SameEmailAndFee_NeitherGeneratesNorInvites()
    {
        var member = _members.AddMember(12, number: 12, email: "igual@example.test");
        member.JoinedOn = new DateOnly(2027, 1, 10);

        await CreateService().UpdateRegistrationAsync(new MemberUpdateCommand(
            12, Values("igual@example.test"), SendInvitation: true, ActorIsBoard: true));

        Assert.Empty(_recurring.EnsureCalls);
        Assert.Empty(_invitations.Invited);
    }

    [Fact]
    public async Task UpdateRegistration_InvalidMonthlyFee_LeavesMemberUnchanged()
    {
        var member = _members.AddMember(12, number: 12, email: "socia@example.test");

        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().UpdateRegistrationAsync(new MemberUpdateCommand(
                12, Values("nova@example.test", feeTypeId: 9), SendInvitation: true, ActorIsBoard: true)));

        Assert.Contains(error.Violations, v => v.Code == MemberRuleCode.RecurringFeeTypeInvalid);
        Assert.Equal("socia@example.test", member.Email);
        Assert.Null(member.RecurringFeeTypeId);
        Assert.Empty(_recurring.EnsureCalls);
        Assert.Empty(_invitations.Invited);
    }

    [Fact]
    public async Task UpdateRegistration_NonBoardChangingRoleHolderEmail_IsRejected()
    {
        var member = _members.AddMember(12, number: 12, email: "tresorera@example.test", roles: [AppRole.Treasurer]);

        var error = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().UpdateRegistrationAsync(new MemberUpdateCommand(
                12, Values("canvi@example.test"), SendInvitation: false, ActorIsBoard: false)));

        Assert.Contains(error.Violations, v => v.Code == MemberRuleCode.EmailRequiresBoard);
        Assert.Equal("tresorera@example.test", member.Email);
    }
}
