using Asocia.Core.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Auth;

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

// Logica comun de inicio de sesion en la web: consume el token, delega en
// IMemberLoginService lo que se guarda en la base de datos y firma la
// cookie (necesita HttpContext, por eso se queda en esta capa).
public sealed class MemberSignInService(
    IMagicLinkService magic,
    IMemberLoginService logins,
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

        var roles = await logins.RecordLoginAsync(result.Member, ct);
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

        return new SignedInMember(result.Member, roles);
    }

    public Task SignOutAsync() => HttpContext.SignOutAsync(AuthSchemes.Cookie);

    public Task<SignedInMember?> FindAsync(int memberId, CancellationToken ct = default) =>
        logins.FindAsync(memberId, ct);

    private HttpContext HttpContext =>
        httpContextAccessor.HttpContext
        ?? throw new InvalidOperationException("El inicio de sesion necesita una peticion HTTP.");
}
