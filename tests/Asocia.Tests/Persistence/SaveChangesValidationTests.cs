using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

// Todas las sobrecargas de SaveChanges rechazan las fechas Local.
public sealed class SaveChangesValidationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public void SaveChangesWithoutAcceptAll_RejectsLocalDates()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(time: factory.Time);
        member.CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Local);
        db.Members.Add(member);

        Assert.Throws<ArgumentException>(() => db.SaveChanges(acceptAllChangesOnSuccess: false));
    }

    [Fact]
    public async Task SaveChangesAsyncWithoutAcceptAll_RejectsLocalDates()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member(time: factory.Time);
        member.CreatedAtUtc = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Local);
        db.Members.Add(member);

        await Assert.ThrowsAsync<ArgumentException>(() => db.SaveChangesAsync(false));
    }

    [Fact]
    public void SaveChangesWithoutAcceptAll_AcceptsUtcDates()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.Members.Add(TestData.Member(time: factory.Time));

        Assert.Equal(1, db.SaveChanges(acceptAllChangesOnSuccess: false));
    }
}
