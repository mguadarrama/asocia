using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Members.UseCases;

// CapitalContributionService de Core con repositorios falsos.
public sealed class CapitalContributionUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeCapitalContributionRepository _contributions = new();
    private readonly FakeCapitalQueries _queries = new();
    private readonly FakeSettingsProvider _settings =
        new(new AssociationSettings { EntityKind = EntityKind.Cooperative });
    private readonly FakeTimeProvider _time = new();

    public CapitalContributionUseCaseTests()
    {
        _members = new(_unitOfWork);
        _members.AddMember(1);
        _members.AddMember(2, roles: [AppRole.Treasurer]);
        _members.AddMember(3, systemAccount: true);
        _queries.Names[2] = "Tresorera Inventada";
    }

    private CapitalContributionService CreateService() =>
        new(_contributions, _members, _queries, _unitOfWork, _settings, _time);

    [Fact]
    public async Task Add_SavesEntryWithHistoryAndActorName()
    {
        var entry = await CreateService().AddAsync(
            new CapitalEntryCommand(1, new DateOnly(2027, 2, 1), 150m, " Aportació ", 2));

        Assert.Equal(150m, entry.Amount);
        Assert.Equal("Tresorera Inventada", entry.RecordedByName);
        Assert.Single(_contributions.Entries);
        var history = Assert.Single(_members.History);
        Assert.Equal(MemberHistoryKind.CapitalAdded, history.Kind);
        Assert.Equal("2027-02-01; 150.00", history.Details);
        Assert.Equal(1, _unitOfWork.SavesInsideTransaction);
    }

    [Fact]
    public async Task Add_RefundBelowZero_IsRejected()
    {
        _contributions.AddEntry(1, 50m);

        var error = await Assert.ThrowsAsync<CapitalContributionException>(
            () => CreateService().AddAsync(new CapitalEntryCommand(1, new DateOnly(2027, 2, 1), -60m, null, 2)));

        Assert.Equal(CapitalErrorCode.NegativeBalance, error.Code);
        Assert.Single(_contributions.Entries);
        Assert.Empty(_members.History);
    }

    [Fact]
    public async Task Update_ChangesEntryAndChecksBalance()
    {
        var existing = _contributions.AddEntry(1, 100m);
        _contributions.AddEntry(1, -40m);

        var error = await Assert.ThrowsAsync<CapitalContributionException>(
            () => CreateService().UpdateAsync(
                1, existing.Id, new CapitalEntryCommand(1, new DateOnly(2027, 2, 1), 30m, null, 2)));
        Assert.Equal(CapitalErrorCode.NegativeBalance, error.Code);

        var entry = await CreateService().UpdateAsync(
            1, existing.Id, new CapitalEntryCommand(1, new DateOnly(2027, 2, 1), 60m, null, 2));
        Assert.Equal(60m, entry.Amount);
        Assert.Equal(MemberHistoryKind.CapitalUpdated, Assert.Single(_members.History).Kind);
    }

    [Fact]
    public async Task Delete_RemovesEntryWithHistory()
    {
        var existing = _contributions.AddEntry(1, 100m);

        await CreateService().DeleteAsync(1, existing.Id, 2);

        Assert.Empty(_contributions.Entries);
        Assert.Equal(MemberHistoryKind.CapitalRemoved, Assert.Single(_members.History).Kind);
    }

    [Fact]
    public async Task Writes_OnSystemAccountOrUnknownEntry_AreRejected()
    {
        var onAccount = await Assert.ThrowsAsync<CapitalContributionException>(
            () => CreateService().AddAsync(new CapitalEntryCommand(3, new DateOnly(2027, 2, 1), 10m, null, 2)));
        Assert.Equal(CapitalErrorCode.MemberNotFound, onAccount.Code);

        var missing = await Assert.ThrowsAsync<CapitalContributionException>(
            () => CreateService().DeleteAsync(1, 999, 2));
        Assert.Equal(CapitalErrorCode.ContributionNotFound, missing.Code);
    }

    [Fact]
    public async Task Association_IsDisabledForReadsAndWrites()
    {
        _settings.Settings = new AssociationSettings { EntityKind = EntityKind.Association };

        Assert.False(await CreateService().IsEnabledAsync());
        var read = await Assert.ThrowsAsync<CapitalContributionException>(
            () => CreateService().GetOverviewAsync());
        Assert.Equal(CapitalErrorCode.Disabled, read.Code);
        Assert.Equal(0, _queries.OverviewCalls);
    }

    [Fact]
    public async Task Reads_GoThroughQueryService()
    {
        await CreateService().GetMemberCapitalAsync(1);
        await CreateService().GetOverviewAsync();

        Assert.Equal(1, _queries.MemberCapitalCalls);
        Assert.Equal(1, _queries.OverviewCalls);
    }
}
