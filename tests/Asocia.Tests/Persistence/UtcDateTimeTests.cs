using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

public sealed class UtcDateTimeTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task SaveAndRead_ReturnsUtcKind()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = TestData.Member(time: factory.Time);
            Assert.Equal(DateTimeKind.Utc, member.CreatedAtUtc.Kind);
            db.Members.Add(member);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.AsNoTracking().SingleAsync();
            Assert.Equal(DateTimeKind.Utc, member.CreatedAtUtc.Kind);
        }
    }

    [Fact]
    public async Task SaveLocalDate_ThrowsArgumentException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(time: factory.Time);
        member.CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Local);
        db.Members.Add(member);

        await Assert.ThrowsAsync<ArgumentException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task FilterByDate_TranslatesToSql()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        var cutoff = new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var old = TestData.Member(time: factory.Time);
            old.CreatedAtUtc = new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc);
            var recent = TestData.Member(time: factory.Time);
            recent.CreatedAtUtc = new DateTime(2027, 3, 10, 12, 0, 0, DateTimeKind.Utc);
            db.Members.Add(old);
            db.Members.Add(recent);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var recent = await db.Members.Where(m => m.CreatedAtUtc > cutoff).ToListAsync();
            Assert.Single(recent);
        }
    }
}
