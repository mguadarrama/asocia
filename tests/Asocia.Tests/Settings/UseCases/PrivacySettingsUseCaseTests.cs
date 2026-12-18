using Asocia.Core.Settings;
using Asocia.Tests.Support;

namespace Asocia.Tests.Settings.UseCases;

// PrivacySettingsService de Core con adaptadores falsos: aviso propio y
// confirmaciones de la anonimización.
public sealed class PrivacySettingsUseCaseTests
{
    private readonly FakePrivacyQueries _queries = new();
    private readonly FakeAssociationSettingsRepository _repository = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeSettingsProvider _provider = new(new AssociationSettings { Id = 1, Name = "Entitat Inventada" });
    private readonly FakeAnonymizer _anonymizer = new();
    private readonly FakeTimeProvider _time = new();

    private PrivacySettingsService CreateService() =>
        new(_queries, _repository, _unitOfWork, _provider, _anonymizer, _time);

    private static PrivacyCandidate Candidate(int id) =>
        new(id, id + 100, $"Exsoci Inventat {id}", new DateOnly(2018, 1, 1), false);

    [Fact]
    public async Task SaveNotice_TrimsSavesAndInvalidatesCache()
    {
        _repository.Row = new AssociationSettings { Id = 1, Name = "Entitat Inventada" };

        await CreateService().SaveNoticeAsync(new PrivacyNoticeCommand("  Avís inventat  "));

        Assert.Equal("Avís inventat", _repository.Row.PrivacyNotice);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, _repository.Row.UpdatedAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(1, _provider.Invalidations);
    }

    [Fact]
    public async Task SaveNotice_Blank_ClearsItAndCreatesRowIfMissing()
    {
        await CreateService().SaveNoticeAsync(new PrivacyNoticeCommand("   "));

        Assert.True(_repository.Added);
        Assert.Null(_repository.Row!.PrivacyNotice);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task SaveNotice_TooLong_ThrowsAndSavesNothing()
    {
        var ex = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => CreateService().SaveNoticeAsync(
                new PrivacyNoticeCommand(new string('a', PrivacyRules.NoticeMaxLength + 1))));

        Assert.Equal(PrivacySettingsErrorCode.NoticeTooLong, ex.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
        Assert.Equal(0, _provider.Invalidations);
    }

    [Fact]
    public async Task Anonymize_UnknownMember_Throws()
    {
        var ex = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => CreateService().AnonymizeAsync(new PrivacyAnonymizeCommand(5, 1, "5")));

        Assert.Equal(PrivacySettingsErrorCode.MemberNotFound, ex.Code);
        Assert.Empty(_anonymizer.Single);
    }

    [Fact]
    public async Task Anonymize_WrongConfirmation_ThrowsWithExpectedNumber()
    {
        _queries.MemberNumbers[5] = 42;

        var ex = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => CreateService().AnonymizeAsync(new PrivacyAnonymizeCommand(5, 1, "41")));

        Assert.Equal(PrivacySettingsErrorCode.ConfirmationMismatch, ex.Code);
        Assert.Equal("42", ex.Expected);
        Assert.Empty(_anonymizer.Single);
    }

    [Fact]
    public async Task Anonymize_RightConfirmation_DelegatesWithoutMemberRequest()
    {
        _queries.MemberNumbers[5] = 42;

        var count = await CreateService().AnonymizeAsync(new PrivacyAnonymizeCommand(5, 1, " 42 "));

        Assert.Equal(1, count);
        Assert.Equal([(5, 1, false)], _anonymizer.Single);
    }

    [Fact]
    public async Task AnonymizeAll_WithoutCandidates_ReturnsZeroWithoutConfirmation()
    {
        var count = await CreateService().AnonymizeAllAsync(new PrivacyAnonymizeAllCommand(1, null));

        Assert.Equal(0, count);
        Assert.Empty(_anonymizer.Many);
    }

    [Fact]
    public async Task AnonymizeAll_WrongCount_Throws()
    {
        _queries.Candidates.AddRange([Candidate(1), Candidate(2)]);

        var ex = await Assert.ThrowsAsync<PrivacySettingsException>(
            () => CreateService().AnonymizeAllAsync(new PrivacyAnonymizeAllCommand(9, "3")));

        Assert.Equal(PrivacySettingsErrorCode.ConfirmationMismatch, ex.Code);
        Assert.Equal("2", ex.Expected);
        Assert.Empty(_anonymizer.Many);
    }

    [Fact]
    public async Task AnonymizeAll_RightCount_AnonymizesEveryCandidate()
    {
        _queries.Candidates.AddRange([Candidate(1), Candidate(2)]);

        var count = await CreateService().AnonymizeAllAsync(new PrivacyAnonymizeAllCommand(9, "2"));

        Assert.Equal(2, count);
        var call = Assert.Single(_anonymizer.Many);
        Assert.Equal([1, 2], call.MemberIds);
        Assert.Equal(9, call.AdminId);
    }

    [Fact]
    public async Task Reads_AreDelegatedToTheQueryService()
    {
        _queries.CandidateCount = 3;
        var service = CreateService();

        Assert.Equal(3, await service.GetCandidateCountAsync());
        Assert.Equal("Aviso inventat", (await service.GetAsync()).PrivacyNotice);
    }
}
