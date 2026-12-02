using Asocia.Core.Auth;
using Asocia.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asocia.Web.Pages.Auth;

// Usar el enlace magico. El token nunca viaja en la URL de la pagina: el
// GET con ?token=... lo guarda en TempData y redirige a /Auth/Verify sin
// query, y el POST de consumo lo lee de ahi. Asi ni el selector de idioma
// ni el historial ven el token. El GET no consume: muestra un boton que
// hace POST (los antivirus y previsualizaciones que abren los enlaces no
// lo gastan). El inicio de sesion en si lo hace MemberSignInService, que
// comparte con POST /api/v1/auth/verify.
[AllowAnonymous]
public sealed class VerifyModel(
    IMagicLinkService magic,
    IMemberSignInService signIn) : PageModel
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

        var signedIn = await signIn.SignInWithMagicLinkAsync(TempData[TokenKey] as string, cancellationToken);
        if (signedIn is null)
        {
            Valid = false;
            return Page();
        }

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
