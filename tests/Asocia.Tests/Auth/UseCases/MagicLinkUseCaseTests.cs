using Asocia.Core.Auth;
using Asocia.Tests.Members.UseCases;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Auth.UseCases;

// MagicLinkService (Core) con repositorios falsos: emisión, límite por
// email, caducidad, consumo de un solo uso y purga. El consumo atómico con
// dos peticiones reales lo prueba MagicLinkTests con SQLite.
public sealed class MagicLinkUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeMemberRepository _members;
    private readonly FakeMagicLinkTokenRepository _tokens;
    private readonly FakeTimeProvider _time = new();
    private readonly AuthOptions _options = new() { MagicLinkMinutes = 15 };

    public MagicLinkUseCaseTests()
    {
        _members = new(_unitOfWork);
        _tokens = new(_members);
    }

    private MagicLinkService Create() => new(_members, _tokens, _unitOfWork, _options, _time);

    [Fact]
    public async Task Issue_ActiveMember_SavesOnlyTheHashWithFifteenMinutes()
    {
        var member = _members.AddMember(1, email: "socia@example.test");

        var result = await Create().IssueAsync(" Socia@Example.Test ");

        Assert.Equal(MagicLinkRequestOutcome.Sent, result.Outcome);
        Assert.Same(member, result.Member);
        Assert.False(string.IsNullOrEmpty(result.Token));
        var stored = Assert.Single(_tokens.Tokens);
        Assert.Equal(MagicLinkTokens.Hash(result.Token!), stored.TokenHash);
        Assert.NotEqual(result.Token, stored.TokenHash);
        var now = _time.GetUtcNow().UtcDateTime;
        Assert.Equal(now, stored.CreatedAtUtc);
        Assert.Equal(now.AddMinutes(15), stored.ExpiresAtUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nadie@example.test")]
    [InlineData("baja@example.test")]
    public async Task Issue_UnknownOrInactive_IssuesNothing(string email)
    {
        _members.AddMember(2, email: "baja@example.test", active: false);

        var result = await Create().IssueAsync(email);

        Assert.Equal(MagicLinkRequestOutcome.Unknown, result.Outcome);
        Assert.Null(result.Member);
        Assert.Null(result.Token);
        Assert.Empty(_tokens.Tokens);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Issue_OverTheLimit_IsRateLimitedUntilTheWindowPasses()
    {
        _members.AddMember(1, email: "socia@example.test");
        var service = Create();
        for (var i = 0; i < MagicLinkService.MaxLinksPerEmail; i++)
        {
            Assert.Equal(MagicLinkRequestOutcome.Sent, (await service.IssueAsync("socia@example.test")).Outcome);
        }

        var limited = await service.IssueAsync("socia@example.test");
        Assert.Equal(MagicLinkRequestOutcome.RateLimited, limited.Outcome);
        Assert.Null(limited.Token);
        Assert.Equal(MagicLinkService.MaxLinksPerEmail, _tokens.Tokens.Count);

        _time.Advance(MagicLinkService.EmailWindow + TimeSpan.FromSeconds(1));
        Assert.Equal(MagicLinkRequestOutcome.Sent, (await service.IssueAsync("socia@example.test")).Outcome);
    }

    [Fact]
    public async Task Issue_MinutesBelowOne_UsesOneMinute()
    {
        _options.MagicLinkMinutes = 0;
        _members.AddMember(1, email: "socia@example.test");

        await Create().IssueAsync("socia@example.test");

        var stored = Assert.Single(_tokens.Tokens);
        Assert.Equal(TimeSpan.FromMinutes(1), stored.ExpiresAtUtc - stored.CreatedAtUtc);
    }

    [Fact]
    public async Task Consume_ValidToken_WorksOnlyOnce()
    {
        var member = _members.AddMember(1, email: "socia@example.test");
        var service = Create();
        var token = (await service.IssueAsync("socia@example.test")).Token!;

        var first = await service.ConsumeAsync(" " + token + " ");
        var second = await service.ConsumeAsync(token);

        Assert.True(first.IsValid);
        Assert.Same(member, first.Member);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, Assert.Single(_tokens.Tokens).UsedAtUtc);
        Assert.False(second.IsValid);
        Assert.Equal(MagicLinkFailure.Used, second.Failure);
    }

    [Fact]
    public async Task Consume_AfterSixteenMinutes_IsExpiredAndStaysUnused()
    {
        _members.AddMember(1, email: "socia@example.test");
        var service = Create();
        var token = (await service.IssueAsync("socia@example.test")).Token!;

        _time.Advance(TimeSpan.FromMinutes(16));
        var result = await service.ConsumeAsync(token);

        Assert.False(result.IsValid);
        Assert.Equal(MagicLinkFailure.Expired, result.Failure);
        Assert.Null(Assert.Single(_tokens.Tokens).UsedAtUtc);
    }

    [Fact]
    public async Task Consume_LosingTheRace_ReturnsUsed()
    {
        _members.AddMember(1, email: "socia@example.test");
        var service = Create();
        var token = (await service.IssueAsync("socia@example.test")).Token!;
        _tokens.LoseNextClaim = true;

        var result = await service.ConsumeAsync(token);

        Assert.False(result.IsValid);
        Assert.Null(result.Member);
        Assert.Equal(MagicLinkFailure.Used, result.Failure);
    }

    [Fact]
    public async Task Validate_ClassifiesNotFoundExpiredAndInactive()
    {
        var member = _members.AddMember(1, email: "socia@example.test");
        var service = Create();
        var token = (await service.IssueAsync("socia@example.test")).Token!;

        Assert.Equal(MagicLinkFailure.NotFound, (await service.ValidateAsync("")).Failure);
        Assert.Equal(MagicLinkFailure.NotFound, (await service.ValidateAsync("no-existe")).Failure);
        Assert.True((await service.ValidateAsync(token)).IsValid);

        member.LeftOn = new DateOnly(2027, 3, 1);
        Assert.Equal(MagicLinkFailure.Inactive, (await service.ValidateAsync(token)).Failure);

        _time.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(MagicLinkFailure.Expired, (await service.ValidateAsync(token)).Failure);
        Assert.Null(Assert.Single(_tokens.Tokens).UsedAtUtc);
    }

    [Fact]
    public async Task Purge_DeletesOnlyTokensExpiredMoreThanSevenDaysAgo()
    {
        var now = _time.GetUtcNow().UtcDateTime;
        _tokens.Add(new MagicLinkToken { MemberId = 1, TokenHash = "a", ExpiresAtUtc = now.AddDays(-8) });
        _tokens.Add(new MagicLinkToken { MemberId = 1, TokenHash = "b", ExpiresAtUtc = now.AddDays(-6) });

        var removed = await Create().PurgeExpiredAsync();

        Assert.Equal(1, removed);
        Assert.Equal("b", Assert.Single(_tokens.Tokens).TokenHash);
    }
}
