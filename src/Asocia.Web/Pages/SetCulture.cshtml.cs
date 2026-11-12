using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Asocia.Web.Pages;

// Recibe el formulario del selector de idioma y guarda la cultura elegida
// en la cookie de cultura estandar. No muestra ningun contenido.
public sealed class SetCultureModel(TimeProvider timeProvider) : PageModel
{
    public IActionResult OnPost(string culture, string? returnUrl)
    {
        if (!string.Equals(culture, "ca", StringComparison.Ordinal)
            && !string.Equals(culture, "es", StringComparison.Ordinal))
        {
            culture = "es";
        }

        Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions
            {
                Expires = timeProvider.GetUtcNow().AddYears(1),
                Path = "/",
                IsEssential = true,
            });

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToPage("/Index");
    }

    public IActionResult OnGet() => RedirectToPage("/Index");
}
