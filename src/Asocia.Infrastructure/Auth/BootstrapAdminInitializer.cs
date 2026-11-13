using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Auth;

// Primer administrador: al arrancar, si no hay ningun socio con rol Admin y
// Auth:BootstrapAdminEmail esta configurado, le da el rol al socio con ese
// email o crea un socio minimo y se lo da. Asi se puede entrar en una
// instalacion nueva. No depende de IMemberRegistryService (tarea 012): usa
// AsociaDbContext directamente.
public sealed class BootstrapAdminInitializer(
    IServiceProvider services,
    IOptions<AuthOptions> options,
    TimeProvider time,
    ILogger<BootstrapAdminInitializer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var email = (options.Value.BootstrapAdminEmail ?? "").Trim().ToLowerInvariant();
        if (email.Length == 0)
        {
            return;
        }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        if (await db.MemberRoles.AnyAsync(r => r.Role == AppRole.Admin, stoppingToken))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        var member = await db.Members.FirstOrDefaultAsync(m => m.Email == email, stoppingToken);
        if (member is null)
        {
            var usedNumbers = await db.Members.Select(m => m.MemberNumber).ToListAsync(stoppingToken);
            var number = usedNumbers.Contains(1) ? usedNumbers.Max() + 1 : 1;
            member = new Member
            {
                MemberNumber = number,
                FirstName = "Administrador",
                LastName = "",
                Email = email,
                JoinedOn = DateOnly.FromDateTime(now),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.Add(member);
            await db.SaveChangesAsync(stoppingToken);
            db.MemberHistoryEntries.Add(
                new MemberHistoryEntry
                {
                    MemberId = member.Id,
                    OccurredAtUtc = now,
                    Kind = MemberHistoryKind.Joined,
                });
        }

        if (!await db.MemberRoles.AnyAsync(
                r => r.MemberId == member.Id && r.Role == AppRole.Admin,
                stoppingToken))
        {
            db.MemberRoles.Add(new MemberRole { MemberId = member.Id, Role = AppRole.Admin });
            db.MemberHistoryEntries.Add(
                new MemberHistoryEntry
                {
                    MemberId = member.Id,
                    OccurredAtUtc = now,
                    Kind = MemberHistoryKind.RolesChanged,
                });
            await db.SaveChangesAsync(stoppingToken);
        }

        logger.LogInformation(
            "Administrador inicial listo (socio numero {MemberNumber}).",
            member.MemberNumber);
    }
}
