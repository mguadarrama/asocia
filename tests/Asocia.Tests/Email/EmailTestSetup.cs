using Asocia.Core.Members;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Asocia.Tests.Email;

// Ayudas locales del modulo Email (la carpeta Support es un contrato
// compartido y no se toca): fabrica con SMTP configurado y sin el
// dispatcher en segundo plano, para que cada test controle cuando se
// procesa la cola llamando a OutboxProcessor.
internal static class EmailTestSetup
{
    internal static Dictionary<string, string?> Smtp(
        string dailyLimit = "0",
        string maxAttempts = "5",
        string pollSeconds = "3600") =>
        new()
        {
            ["Email:Smtp:Host"] = "smtp.example.org",
            ["Email:FromAddress"] = "no-reply@example.org",
            ["Email:DailyLimit"] = dailyLimit,
            ["Email:MaxAttempts"] = maxAttempts,
            ["Email:PollSeconds"] = pollSeconds,
        };

    internal static WebApplicationFactory<Program> Create(
        TempDataPath data,
        IDictionary<string, string?>? emailSettings = null,
        bool removeDispatcher = true,
        Action<IServiceCollection>? configure = null,
        Action<ILoggingBuilder>? configureLogging = null) =>
        new AsociaWebFactory(data.Path).WithWebHostBuilder(builder =>
        {
            if (emailSettings is not null)
            {
                foreach (var (key, value) in emailSettings)
                {
                    builder.UseSetting(key, value);
                }
            }

            if (configureLogging is not null)
            {
                builder.ConfigureLogging(configureLogging);
            }

            builder.ConfigureTestServices(services =>
            {
                if (removeDispatcher)
                {
                    var hosted = services.FirstOrDefault(d => d.ImplementationType == typeof(OutboxDispatcher));
                    if (hosted is not null)
                    {
                        services.Remove(hosted);
                    }
                }

                configure?.Invoke(services);
            });
        });

    internal static async Task<int> AddMemberAsync(IServiceProvider services, AppRole? role = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();

        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member.Id;
    }
}
