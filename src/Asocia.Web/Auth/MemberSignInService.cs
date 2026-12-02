using Asocia.Core.Auth;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Auth;

// Socio que acaba de entrar o que ya tiene sesion, con sus roles. Lo usan
// la pagina Razor de verificacion y los endpoints de la API para que el
// inicio de sesion sea exactamente el mismo en los dos sitios.
public sealed record SignedInMember(Member Member, IReadOnlyList<AppRole> Roles);

public interface IMemberSignInService
{
    // Consume el enlace magico, marca LastLoginAtUtc, crea el principal y
    // firma la cookie de sesion con la duracion configurada. Null si el
    // token no vale (caducado, usado, desconocido o de un socio de baja).
    Task<SignedInMember?> SignInWithMagicLinkAsync(string? token, CancellationToken ct = default);

    Task SignOutAsync();

    // Lee el socio y sus roles para responder a /me. Null si ya no existe.
    Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default);
}

// Logica comun de inicio de sesion. No conoce la interfaz: la pagina de
// verificacion y la API la comparten, asi que el comportamiento (consumo
// del token, LastLoginAtUtc, claims, duracion de la cookie) no diverge.
public sealed class MemberSignInService(
    IMagicLinkService magic,
    AsociaDbContext db,
    IOptions<AuthOptions> options,
    TimeProvider time,
    IHttpContextAccessor httpContextAccessor) : IMemberSignInService
{
    public async Task<SignedInMember?> SignInWithMagicLinkAsync(
        string? token, CancellationToken ct = default)
    {
        var result = string.IsNullOrEmpty(token)
            ? new MagicLinkValidationResult(false, null, MagicLinkFailure.NotFound)
            : await magic.ConsumeAsync(token, ct);
        if (!result.IsValid || result.Member is null)
        {
            return null;
        }

        // Estado de acceso: se marca en la misma unidad de trabajo que el
        // inicio de sesion (el mismo DbContext del scope).
        result.Member.LastLoginAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        var roles = await db.MemberRoles
            .Where(r => r.MemberId == result.Member.Id)
            .Select(r => r.Role)
            .ToListAsync(ct);
        var principal = AuthClaims.CreatePrincipal(result.Member, roles, AuthSchemes.Cookie);
        var days = Math.Max(1, options.Value.SessionDays);
        await HttpContext.SignInAsync(
            AuthSchemes.Cookie,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                AllowRefresh = true,
                ExpiresUtc = time.GetUtcNow().AddDays(days),
            });

        return new SignedInMember(result.Member, Sort(roles));
    }

    public Task SignOutAsync() => HttpContext.SignOutAsync(AuthSchemes.Cookie);

    public async Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default)
    {
        var member = await db.Members
            .AsNoTracking()
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
        if (member is null)
        {
            return null;
        }

        return new SignedInMember(member, Sort(member.Roles.Select(r => r.Role)));
    }

    private HttpContext HttpContext =>
        httpContextAccessor.HttpContext
        ?? throw new InvalidOperationException("El inicio de sesion necesita una peticion HTTP.");

    private static IReadOnlyList<AppRole> Sort(IEnumerable<AppRole> roles) =>
        roles.OrderBy(r => r).ToList();
}
