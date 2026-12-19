using Asocia.Core.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Email;

// IOutboxService con SQLite real: estadísticas de la cola, lista de fallidos
// y reintento, con los adaptadores EF.
public sealed class OutboxServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static OutboxMessage Message(
        OutboxStatus status,
        TimeProvider time,
        string subject = "Asunto de prueba",
        int attempts = 0)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return new OutboxMessage
        {
            ToAddress = "socia@example.org",
            Subject = subject,
            HtmlBody = "<p>Hola</p>",
            TextBody = "Hola",
            Priority = EmailPriority.Normal,
            Status = status,
            Attempts = attempts,
            NotBeforeUtc = now,
            CreatedAtUtc = now,
            SentAtUtc = status == OutboxStatus.Sent ? now : null,
            LastError = status == OutboxStatus.Failed ? "InvalidOperationException: fallo simulado" : null,
            Category = "notice",
        };
    }

    private static async Task SeedAsync(IServiceProvider services, params OutboxMessage[] messages)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.OutboxMessages.AddRange(messages);
        await db.SaveChangesAsync();
    }

    // Un solo arranque para las tres consultas del adaptador EF: recuentos
    // por estado y de enviados hoy, lista de fallidos (OutboxQueryService) y
    // reintento. Las reglas del servicio las prueba OutboxUseCaseTests.
    [Fact]
    public async Task StatsListAndRetry_WorkOnTheRealDatabase()
    {
        using var factory = CreateFactory();
        var older = Message(OutboxStatus.Failed, factory.Time, "Antiguo", attempts: 5);
        var newer = Message(OutboxStatus.Failed, factory.Time, "Reciente", attempts: 5);
        newer.CreatedAtUtc = older.CreatedAtUtc.AddMinutes(5);
        await SeedAsync(
            factory.Services,
            older,
            newer,
            Message(OutboxStatus.Pending, factory.Time),
            Message(OutboxStatus.Pending, factory.Time),
            Message(OutboxStatus.Sent, factory.Time, "Enviado"));

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOutboxService>();

            var stats = await service.GetStatsAsync();
            Assert.Equal(2, stats.Pending);
            Assert.Equal(1, stats.SentToday);
            Assert.Equal(2, stats.Failed);
            var options = scope.ServiceProvider.GetRequiredService<
                Microsoft.Extensions.Options.IOptions<Asocia.Infrastructure.Email.EmailOptions>>();
            Assert.Equal(options.Value.DailyLimit, stats.DailyLimit);

            var rows = await service.ListFailedAsync(take: 1);
            var row = Assert.Single(rows);
            Assert.Equal("Reciente", row.Subject);
            Assert.Equal(5, row.Attempts);
            Assert.Equal("socia@example.org", row.ToAddress);
            Assert.NotNull(row.LastError);

            var all = await service.ListFailedAsync();
            Assert.Equal(["Reciente", "Antiguo"], all.Select(r => r.Subject));
        }

        int count;
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IOutboxService>();
            count = await service.RetryFailedAsync();
        }

        Assert.Equal(2, count);

        using (var check = factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var retried = await db.OutboxMessages
                .Where(m => m.Subject == "Antiguo" || m.Subject == "Reciente")
                .ToListAsync();
            Assert.Equal(2, retried.Count);
            Assert.All(retried, failed =>
            {
                Assert.Equal(OutboxStatus.Pending, failed.Status);
                Assert.Equal(0, failed.Attempts);
                Assert.Null(failed.LastError);
                Assert.Equal(factory.Time.GetUtcNow().UtcDateTime, failed.NotBeforeUtc);
            });
            var sent = await db.OutboxMessages.SingleAsync(m => m.Subject == "Enviado");
            Assert.Equal(OutboxStatus.Sent, sent.Status);
        }
    }
}
