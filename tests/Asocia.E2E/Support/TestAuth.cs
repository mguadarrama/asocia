using System.Security.Claims;
using System.Text.Encodings.Web;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Asocia.E2E.Support;

// Esquema de autenticacion solo para tests: la cabecera X-Test-Member
// autentica como ese socio, con sus roles leidos de la base de datos.
// Nunca existe en la app. (Duplicado del de Asocia.Tests: cada proyecto
// de tests tiene el suyo.)
public static class TestAuth
{
    public const string Scheme = "Test";
    public const string MemberHeader = "X-Test-Member";
}

public sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(TestAuth.MemberHeader, out var values)
            || !int.TryParse(values.FirstOrDefault(), out var memberId))
        {
            return AuthenticateResult.NoResult();
        }

        using var scope = Context.RequestServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var member = await db.Members.FindAsync(memberId);
        if (member is null || !member.IsActive)
        {
            return AuthenticateResult.Fail("Socio desconocido o de baja.");
        }

        var roles = await db.MemberRoles
            .Where(r => r.MemberId == memberId)
            .Select(r => r.Role.ToString())
            .ToListAsync();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, member.Id.ToString()),
            new(ClaimTypes.Name, member.FullName),
        };
        if (member.Email is not null)
        {
            claims.Add(new Claim(ClaimTypes.Email, member.Email));
        }

        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, TestAuth.Scheme));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, TestAuth.Scheme));
    }
}
