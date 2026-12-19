using Asocia.Core.Audit;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Audit.UseCases;

// AuditLog (Core) con adaptadores falsos: el instante sale de TimeProvider y
// la lectura se reenvía con el tamaño de página acotado.
public sealed class AuditLogUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeAuditRepository _entries = new();
    private readonly FakeAuditQueries _queries = new();
    private readonly FakeTimeProvider _time = new();

    private AuditLog Create() => new(_entries, _queries, _unitOfWork, _time);

    [Fact]
    public async Task Record_SavesTheEntryWithTheServerInstant()
    {
        await Create().RecordAsync(new AuditRecord(
            "members.export", 4, "Secretary,Admin", "/members", null, "GET"));

        var entry = Assert.Single(_entries.Entries);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, entry.OccurredAtUtc);
        Assert.Equal(4, entry.ActorMemberId);
        Assert.Equal("Secretary,Admin", entry.ActorRoles);
        Assert.Equal("members.export", entry.Action);
        Assert.Equal("/members", entry.TargetType);
        Assert.Null(entry.TargetId);
        Assert.Equal("GET", entry.Details);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Record_Null_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => Create().RecordAsync(null!));
        Assert.Empty(_entries.Entries);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(50, 50)]
    [InlineData(1000, 200)]
    public async Task List_BoundsThePageSize(int pageSize, int expected)
    {
        await Create().ListAsync(2, pageSize);

        Assert.Equal((2, expected), _queries.LastRequest);
    }

    private sealed class FakeAuditRepository : IAuditRepository
    {
        public List<AuditEntry> Entries { get; } = [];

        public void Add(AuditEntry entry) => Entries.Add(entry);
    }

    private sealed class FakeAuditQueries : IAuditQueryService
    {
        public (int Page, int PageSize)? LastRequest { get; private set; }

        public Task<AuditPage> ListAsync(int page, int pageSize, CancellationToken ct = default)
        {
            LastRequest = (page, pageSize);
            return Task.FromResult(new AuditPage([], 0, 1, pageSize, 1));
        }
    }
}
