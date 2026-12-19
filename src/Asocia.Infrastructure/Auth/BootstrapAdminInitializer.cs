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
// email o crea una cuenta tecnica (no un socio) y se lo da. Asi se puede
// entrar en una instalacion nueva sin ocupar un numero de socio ni generar
// cuotas. No depende de IMemberRegistryService (tarea 012): usa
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

        var member = await db.Members.FirstOrDefaultAsync(m => m.Email == email, stoppingToken);
        if (member is null)
        {
            var accounts = scope.ServiceProvider.GetRequiredService<SystemAccountManager>();
            var (created, error) = await accounts.CreateAsync(
                SystemAccountManager.DefaultFirstName, email, stoppingToken);
            if (created is null)
            {
                logger.LogWarning(
                    "No se ha podido crear la cuenta tecnica del administrador inicial: {Error}.",
                    error);
                return;
            }

            logger.LogInformation(
                "Administrador inicial listo (cuenta tecnica {Email}).", created.Email);
            return;
        }

        // Si el email ya es de un socio, se le da el rol Admin como antes:
        // deja de ser una cuenta tecnica y sigue en el registro.
        if (!await db.MemberRoles.AnyAsync(
                r => r.MemberId == member.Id && r.Role == AppRole.Admin,
                stoppingToken))
        {
            var now = time.GetUtcNow().UtcDateTime;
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
            "Administrador inicial listo ({FullName}, socio numero {MemberNumber}).",
            member.FullName,
            member.MemberNumber);
    }
}
