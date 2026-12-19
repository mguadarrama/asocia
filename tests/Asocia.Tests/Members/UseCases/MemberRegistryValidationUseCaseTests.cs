using Asocia.Core.Members;
using Asocia.Tests.Fees.UseCases;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// Validaciones de MemberRegistryService (alta, edición, baja, readmisión e
// importación) con repositorios falsos. Antes se probaban con SQLite en
// MemberRegistryServiceTests, MemberRegistryCommandTests,
// MemberLeaveDateTests, MemberAccessTests, MemberAliasTests y
// SystemAccountAccessTests (tarea 277).
public sealed class MemberRegistryValidationUseCaseTests
{
    private static readonly DateOnly Today = new(2027, 4, 1);

    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeMemberRoleRepository _roles;
    private readonly FakeAssociationClock _clock = new(Today);
    private readonly FakeFeeChargeRepository _charges;
    private readonly FakeTimeProvider _time = new();

    public MemberRegistryValidationUseCaseTests()
    {
        _members = new(_unitOfWork);
        _roles = new(_members.Members);
        _charges = new(_unitOfWork);
        _clock.UnitOfWork = _unitOfWork;
    }

    private MemberRegistryService CreateService() =>
        new(
            _members,
            _unitOfWork,
            _time,
            _clock,
            new FakeRoleAssignment(_unitOfWork),
            _charges,
            new FakeEmailChangeNotifier(),
            new SystemAccountManager(_members, _roles, _unitOfWork, _time));

    private static Member NewMember(int number, string? email = "socia@example.test") => new()
    {
        MemberNumber = number,
        FirstName = "Júlia",
        LastName = "Ferrer Casals",
        Email = email,
        JoinedOn = new DateOnly(2027, 1, 10),
    };

    // Los mismos valores que la ficha guardada: solo cambia lo que el test toque.
    private static Member ValuesOf(Member member) => new()
    {
        MemberNumber = member.MemberNumber,
        FirstName = member.FirstName,
        LastName = member.LastName,
        Email = member.Email,
        JoinedOn = member.JoinedOn,
        Alias = member.Alias,
        CoHolderName = member.CoHolderName,
    };

    [Fact]
    public async Task Create_FutureJoinedOn_ThrowsJoinedInFuture()
    {
        var member = NewMember(7);
        member.JoinedOn = Today.AddDays(1);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().CreateAsync(member));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.JoinedInFuture);
        Assert.Empty(_members.Members);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Create_WithoutEmail_ThrowsEmailRequired(string? email)
    {
        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().CreateAsync(NewMember(201, email)));

        Assert.Contains(
            ex.Violations,
            v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailRequired);
        Assert.Empty(_members.Members);
    }

    [Fact]
    public async Task Update_RemovingEmail_ThrowsEmailRequired()
    {
        var member = _members.AddMember(1);
        var values = ValuesOf(member);
        values.Email = null;

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().UpdateAsync(1, values));

        Assert.Contains(
            ex.Violations,
            v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailRequired);
        Assert.Equal("persona1@example.test", member.Email);
    }

    [Fact]
    public async Task Create_TrimsAliasAndCoHolder_AndBlanksBecomeNull()
    {
        var trimmedValues = NewMember(71, "jordi71@example.test");
        trimmedValues.Alias = "  Parella Pere  ";
        trimmedValues.CoHolderName = "  Maria Roig  ";
        var blankValues = NewMember(72, "anna72@example.test");
        blankValues.Alias = "   ";
        blankValues.CoHolderName = "   ";

        var trimmed = await CreateService().CreateAsync(trimmedValues);
        var blank = await CreateService().CreateAsync(blankValues);

        Assert.Equal("Parella Pere", trimmed.Alias);
        Assert.Equal("Maria Roig", trimmed.CoHolderName);
        Assert.Null(blank.Alias);
        Assert.Null(blank.CoHolderName);
    }

    [Theory]
    [InlineData(nameof(Member.Alias), 101)]
    [InlineData(nameof(Member.CoHolderName), 201)]
    public async Task Create_AliasOrCoHolderTooLong_ThrowsTooLong(string field, int length)
    {
        var member = NewMember(73);
        if (field == nameof(Member.Alias))
        {
            member.Alias = new string('a', length);
        }
        else
        {
            member.CoHolderName = new string('a', length);
        }

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().CreateAsync(member));

        Assert.Contains(ex.Violations, v => v.Field == field && v.Code == MemberRuleCode.TooLong);
        Assert.Empty(_members.Members);
    }

    [Theory]
    [InlineData(nameof(Member.Alias))]
    [InlineData(nameof(Member.CoHolderName))]
    public async Task Update_AliasOrCoHolderChange_RecordsHistoryWithoutValues(string field)
    {
        var member = _members.AddMember(74);
        var values = ValuesOf(member);
        if (field == nameof(Member.Alias))
        {
            values.Alias = "Parella";
        }
        else
        {
            values.CoHolderName = "Parella";
        }

        var changed = await CreateService().UpdateAsync(74, values);

        Assert.Equal([field], changed);
        var entry = Assert.Single(_members.History, h => h.Kind == MemberHistoryKind.DataChanged);
        Assert.Contains(field, entry.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Parella", entry.Details ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leave_AlreadyLeft_ThrowsAlreadyLeft()
    {
        var member = _members.AddMember(1, active: false);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().LeaveAsync(new MemberLeaveCommand(1, Today, LeaveReason.Voluntary)));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.AlreadyLeft);
        Assert.Equal(new DateOnly(2026, 1, 1), member.LeftOn);
        Assert.Empty(_members.History);
    }

    [Fact]
    public async Task Leave_FutureDate_ThrowsLeftInFuture()
    {
        var member = _members.AddMember(1);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().LeaveAsync(
                new MemberLeaveCommand(1, Today.AddDays(1), LeaveReason.Voluntary)));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.LeftInFuture);
        Assert.Null(member.LeftOn);
        Assert.Empty(_members.History);
    }

    [Fact]
    public async Task UpdateLeave_DateBeforeJoined_ThrowsLeftBeforeJoined()
    {
        var member = _members.AddMember(1, active: false, joinedOn: new DateOnly(2027, 1, 10));
        member.LeftOn = new DateOnly(2027, 2, 10);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().UpdateLeaveAsync(
                new MemberLeaveUpdateCommand(1, new DateOnly(2027, 1, 9), LeaveReason.Voluntary)));

        Assert.Contains(
            ex.Violations,
            v => v.Field == nameof(Member.LeftOn) && v.Code == MemberRuleCode.LeftBeforeJoined);
        Assert.Equal(new DateOnly(2027, 2, 10), member.LeftOn);
    }

    [Fact]
    public async Task UpdateLeave_ActiveMember_ThrowsAlreadyActive()
    {
        var member = _members.AddMember(1);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().UpdateLeaveAsync(
                new MemberLeaveUpdateCommand(1, new DateOnly(2027, 3, 15), LeaveReason.Voluntary)));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.AlreadyActive);
        Assert.Null(member.LeftOn);
    }

    [Fact]
    public async Task Rejoin_ActiveMember_ThrowsAlreadyActive()
    {
        _members.AddMember(1);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().RejoinAsync(new MemberRejoinCommand(1, Today)));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.AlreadyActive);
        Assert.Empty(_members.History);
    }

    [Fact]
    public async Task Rejoin_WithoutEmail_ThrowsEmailRequiredAndStaysInactive()
    {
        var member = _members.AddMember(1, active: false);
        member.Email = null;

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().RejoinAsync(1, Today));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.EmailRequired);
        Assert.False(member.IsActive);
    }

    // Una cuenta técnica no es un socio: ni se da de baja ni se readmite
    // desde el registro de socios.
    [Fact]
    public async Task Rejoin_SystemAccount_IsRejected()
    {
        var account = _members.AddMember(1, active: false, systemAccount: true);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => CreateService().RejoinAsync(1, Today));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.SystemAccount);
        Assert.NotNull(account.LeftOn);
    }

    [Fact]
    public async Task PreviewImport_MissingEmailRow_IsError()
    {
        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn\n"
            + "301;Marta;Puig Soler;socia301@example.test;;;10/01/2027\n"
            + "302;Sense;Correu;;;\n";

        var preview = await CreateService().PreviewImportAsync(content);

        Assert.Single(preview.ValidRows);
        var error = Assert.Single(preview.ErrorRows);
        Assert.Contains(
            error.Violations,
            v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailRequired);
    }

    [Fact]
    public async Task Import_CoHolderOptionalColumn_RoundTrips()
    {
        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn;CoHolderName\n"
            + "221;Marta;Puig Soler;socia221@example.test;;;10/01/2027;Maria Roig\n"
            + "222;Jordi;Vila Roca;soci222@example.test;;;10/01/2027;\n";

        var preview = await CreateService().PreviewImportAsync(content);
        Assert.Equal(2, preview.ValidRows.Count);
        Assert.Empty(preview.ErrorRows);

        await CreateService().CommitImportAsync(preview);

        Assert.Equal("Maria Roig", _members.Members.Single(m => m.MemberNumber == 221).CoHolderName);
        Assert.Null(_members.Members.Single(m => m.MemberNumber == 222).CoHolderName);
    }
}
