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

// Usar el enlace magico. El GET no consume el token: muestra un boton que
// hace POST (los antivirus y previsualizaciones que abren los enlaces no
// lo gastan). El POST comprueba el hash, lo marca como usado y crea la
// cookie de sesion.
[AllowAnonymous]
public sealed class VerifyModel(
    IMagicLinkService magic,
    AsociaDbContext db,
    IOptions<AuthOptions> options,
    TimeProvider time) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Token { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    // Solo para el GET: si el enlace es valido se muestra el boton.
    public bool Valid { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Valid = (await magic.ValidateAsync(Token ?? "", cancellationToken)).IsValid;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var result = await magic.ConsumeAsync(Token ?? "", cancellationToken);
        if (!result.IsValid || result.Member is null)
        {
            Valid = false;
            return Page();
        }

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
}
