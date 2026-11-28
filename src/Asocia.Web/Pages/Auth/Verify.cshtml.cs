using Asocia.Core.Auth;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Web.Pages.Auth;

// Usar el enlace magico. El token nunca viaja en la URL de la pagina: el
// GET con ?token=... lo guarda en TempData y redirige a /Auth/Verify sin
// query, y el POST de consumo lo lee de ahi. Asi ni el selector de idioma
// ni el historial ven el token. El GET no consume: muestra un boton que
// hace POST (los antivirus y previsualizaciones que abren los enlaces no
// lo gastan).
[AllowAnonymous]
public sealed class VerifyModel(
    IMagicLinkService magic,
    AsociaDbContext db,
    IOptions<AuthOptions> options,
    TimeProvider time) : PageModel
{
    private const string TokenKey = "MagicLinkToken";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    // Solo para el GET limpio: si hay un token pendiente valido se muestra
    // el boton.
    public bool Valid { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? token, CancellationToken cancellationToken)
    {
        SetSecurityHeaders();

        if (!string.IsNullOrEmpty(token))
        {
            TempData[TokenKey] = token;
            return RedirectToPage(new { returnUrl = ReturnUrl });
        }

        var pending = TempData.Peek(TokenKey) as string;
        Valid = !string.IsNullOrEmpty(pending)
            && (await magic.ValidateAsync(pending, cancellationToken)).IsValid;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        SetSecurityHeaders();

        var token = TempData[TokenKey] as string;
        var result = string.IsNullOrEmpty(token)
            ? new MagicLinkValidationResult(false, null, MagicLinkFailure.NotFound)
            : await magic.ConsumeAsync(token, cancellationToken);
        if (!result.IsValid || result.Member is null)
        {
            Valid = false;
            return Page();
        }

        // Estado de acceso: se marca en la misma unidad de trabajo que el
        // inicio de sesión (el mismo DbContext del scope).
        result.Member.LastLoginAtUtc = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        var roles = await db.MemberRoles
            .Where(r => r.MemberId == result.Member.Id)
            .Select(r => r.Role)
            .ToListAsync(cancellationToken);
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

        if (!string.IsNullOrEmpty(ReturnUrl) && Url.IsLocalUrl(ReturnUrl))
        {
            return LocalRedirect(ReturnUrl);
        }

        return RedirectToPage("/Index");
    }

    // El token ya no esta en la URL, pero la pagina lo maneja: ni el
    // referer ni la cache pueden filtrarlo.
    private void SetSecurityHeaders()
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "no-store";
    }
}
