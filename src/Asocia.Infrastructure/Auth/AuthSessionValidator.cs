using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Asocia.Core.Auth;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Auth;

// Valida la cookie en cada peticion (como maximo una vez cada 5 minutos por
// cookie): si el socio esta de baja o su SecurityStamp ha cambiado, se
// cierra la sesion; si sus roles han cambiado, se renuevan los claims.
public sealed class AuthSessionValidator(AsociaDbContext db, TimeProvider time)
{
    public const string LastCheckKey = "asocia:last-check";

    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(5);

    public async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var now = time.GetUtcNow();
        if (context.Properties.Items.TryGetValue(LastCheckKey, out var raw)
            && long.TryParse(raw, out var last)
            && now - DateTimeOffset.FromUnixTimeSeconds(last) < CheckInterval)
        {
            return;
        }

        var principal = context.Principal;
        var stamp = principal?.FindFirst(AuthClaims.SecurityStamp)?.Value;
        if (principal is null
            || !int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var memberId))
        {
            await RejectAsync(context);
            return;
        }

        var member = await db.Members
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId);
        if (member is null || !member.IsActive || !StampMatches(member.SecurityStamp, stamp))
        {
            await RejectAsync(context);
            return;
        }

        var roles = member.Roles.Select(r => r.Role).ToList();
        var currentRoles = new HashSet<string>(principal.FindAll(ClaimTypes.Role).Select(c => c.Value), StringComparer.Ordinal);
        var freshRoles = new HashSet<string>(roles.Select(r => r.ToString()), StringComparer.Ordinal);
        if (!currentRoles.SetEquals(freshRoles))
        {
            context.ReplacePrincipal(AuthClaims.CreatePrincipal(member, roles, context.Scheme.Name));
        }

        context.Properties.Items[LastCheckKey] = now.ToUnixTimeSeconds().ToString();
        context.ShouldRenew = true;
    }

    private static bool StampMatches(string expected, string? actual)
    {
        if (actual is null || actual.Length != expected.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(actual));
    }

    private static Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        return context.HttpContext.SignOutAsync(context.Scheme.Name);
    }
}
