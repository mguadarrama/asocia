using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// MemberAnonymizationService de Core. Lo que se borra en otros módulos lo
// prueban los tests de integración (MemberAnonymization*Tests) contra
// SQLite; aquí, las reglas y la ficha.
public sealed class MemberAnonymizationUseCaseTests
{
    private static readonly DateOnly Today = new(2027, 4, 1);

    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakePersonalDataEraser _eraser;
    private readonly FakeSettingsProvider _settings = new(new AssociationSettings { AnonymizeAfterYears = 5 });
    private readonly FakeAssociationClock _clock = new(Today);
    private readonly FakeTimeProvider _time = new();

    public MemberAnonymizationUseCaseTests()
    {
        _members = new(_unitOfWork);
        _eraser = new(_unitOfWork);
        _clock.UnitOfWork = _unitOfWork;
        _members.AddMember(1, roles: [AppRole.Admin]);
    }

    private MemberAnonymizationService CreateService() =>
        new(_members, _eraser, _unitOfWork, _settings, _clock, _time);

    private Member AddFormerMember(int id, DateOnly leftOn)
    {
        var member = _members.AddMember(id, number: 40 + id, active: false);
        member.LeftOn = leftOn;
        member.Alias = "Àlies";
        member.Phone = "600000000";
        member.LeaveReason = LeaveReason.Deceased;
        return member;
    }

    [Fact]
    public async Task Anonymize_AfterRetention_ClearsFieldsAndErasesCopiesInsideTransaction()
    {
        var member = AddFormerMember(2, new DateOnly(2020, 1, 1));
        var oldEmail = member.Email;

        await CreateService().AnonymizeAsync(2, adminMemberId: 1);

        Assert.Equal(MemberAnonymization.AnonymizedFirstName, member.FirstName);
        Assert.Equal(MemberAnonymization.AnonymizedLastName(42), member.LastName);
        Assert.Equal(MemberAnonymization.AnonymousEmail(2), member.Email);
        Assert.Null(member.Alias);
        Assert.Null(member.Phone);
        Assert.Null(member.LeaveReason);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, member.AnonymizedAtUtc);

        var (erasure, inTransaction) = Assert.Single(_eraser.Erased);
        Assert.True(inTransaction);
        Assert.Equal(new MemberErasure(2, 42, oldEmail, "Persona Inventada 2", "Àlies", member.AnonymizedAtUtc!.Value), erasure);

        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.Anonymized, entry.Kind);
        Assert.Equal(1, entry.ByMemberId);
        Assert.False(_clock.CalledInsideTransaction);
        Assert.Equal(1, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task Anonymize_BeforeRetention_NeedsMemberRequest()
    {
        var member = AddFormerMember(2, new DateOnly(2026, 6, 1));

        var error = await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => CreateService().AnonymizeAsync(2, 1));
        Assert.Equal(MemberAnonymizationError.RetentionNotElapsed, error.Error);
        Assert.Empty(_eraser.Erased);

        await CreateService().AnonymizeAsync(2, 1, atMemberRequest: true);
        var entry = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.AnonymizedAtRequest, entry.Kind);
        Assert.Null(entry.Details);
        Assert.Equal(1, entry.ByMemberId);
        Assert.NotNull(member.AnonymizedAtUtc);
    }

    // Sin plazo configurado no hay candidatos: solo se anonimiza a petición.
    [Fact]
    public async Task Anonymize_WithoutRetentionConfigured_NeedsMemberRequest()
    {
        var settings = new FakeSettingsProvider(new AssociationSettings { AnonymizeAfterYears = null });
        var member = AddFormerMember(2, new DateOnly(2000, 1, 1));
        var service = new MemberAnonymizationService(_members, _eraser, _unitOfWork, settings, _clock, _time);

        var error = await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => service.AnonymizeAsync(2, 1));

        Assert.Equal(MemberAnonymizationError.RetentionNotElapsed, error.Error);
        Assert.Null(member.AnonymizedAtUtc);
        Assert.Empty(_eraser.Erased);
    }

    [Fact]
    public async Task Anonymize_AlreadyAnonymized_IsRejected()
    {
        AddFormerMember(2, new DateOnly(2020, 1, 1));
        await CreateService().AnonymizeAsync(2, 1);

        var error = await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => CreateService().AnonymizeAsync(2, 1));

        Assert.Equal(MemberAnonymizationError.AlreadyAnonymized, error.Error);
        Assert.Single(_eraser.Erased);
    }

    [Fact]
    public async Task Anonymize_ActiveMember_IsRejected()
    {
        _members.AddMember(2);

        var error = await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => CreateService().AnonymizeAsync(2, 1, atMemberRequest: true));

        Assert.Equal(MemberAnonymizationError.NotLeft, error.Error);
    }

    [Fact]
    public async Task Anonymize_WrongConfirmation_IsRejected()
    {
        AddFormerMember(2, new DateOnly(2020, 1, 1));

        var error = await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => CreateService().AnonymizeAsync(new MemberAnonymizationCommand(2, 1, false, "41")));

        Assert.Equal(MemberAnonymizationError.NumberMismatch, error.Error);
        Assert.Equal(0, _unitOfWork.TransactionsCommitted);
    }

    [Fact]
    public async Task AnonymizeMany_AllInOneTransaction()
    {
        AddFormerMember(2, new DateOnly(2020, 1, 1));
        AddFormerMember(3, new DateOnly(2019, 1, 1));

        var count = await CreateService().AnonymizeManyAsync([2, 3, 2], adminMemberId: 1);

        Assert.Equal(2, count);
        Assert.Equal(2, _eraser.Erased.Count);
        Assert.Equal(1, _unitOfWork.TransactionsBegun);
        Assert.Equal(1, _unitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task Anonymize_InactiveAdmin_IsRejected()
    {
        AddFormerMember(2, new DateOnly(2020, 1, 1));
        _members.Members.Single(m => m.Id == 1).LeftOn = new DateOnly(2026, 1, 1);

        var error = await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => CreateService().AnonymizeAsync(2, 1));

        Assert.Equal(MemberAnonymizationError.AdminNotActive, error.Error);
    }
}
