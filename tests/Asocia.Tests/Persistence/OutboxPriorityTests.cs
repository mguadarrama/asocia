using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

public sealed class OutboxPriorityTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task OrderedByPriority_ReturnsHigh_Normal_Bulk()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.OutboxMessages.Add(TestData.Outbox(EmailPriority.Bulk));
            db.OutboxMessages.Add(TestData.Outbox(EmailPriority.High));
            db.OutboxMessages.Add(TestData.Outbox(EmailPriority.Normal));
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var priorities = await db.OutboxMessages
                .OrderBy(m => m.Priority)
                .Select(m => m.Priority)
                .ToListAsync();

            Assert.Equal([EmailPriority.High, EmailPriority.Normal, EmailPriority.Bulk], priorities);
        }

        using var connection = new SqliteConnection($"Data Source={Path.Combine(_data.Path, "app.db")}");
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT Priority FROM OutboxMessages ORDER BY Priority;";
        var raw = new List<long>();
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            raw.Add(reader.GetInt64(0));
        }

        Assert.Equal([0L, 1L, 2L], raw);
    }
}
