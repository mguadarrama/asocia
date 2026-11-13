using System.Net.Mail;
using Asocia.Infrastructure.Auth;
using Asocia.Web.Modules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Asocia.Web.Pages.Auth;

// Pedir el enlace magico. Siempre responde con el mismo mensaje e
// inmediatamente, exista o no el email, para no revelar quien es socio ni
// cuanto tarda la emision: valida el formato, aplica el limitador por IP
// y mete el email normalizado en la cola, que un consumidor procesa en
// segundo plano.
[AllowAnonymous]
[EnableRateLimiting(AuthModule.MagicLinkPolicy)]
public sealed class LoginModel(
    LoginRequestQueue loginRequests,
    ILogger<LoginModel> logger) : PageModel
{
    [BindProperty]
    public string Email { get; set; } = "";

    public bool Sent { get; private set; }

    public IActionResult OnGet(string? sent = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }

        Sent = sent == "1";
        return Page();
    }

    public IActionResult OnPost()
    {
        var normalized = (Email ?? "").Trim().ToLowerInvariant();
        if (IsPlausibleEmail(normalized))
        {
            if (!loginRequests.TryEnqueue(normalized))
            {
                logger.LogWarning("Cola de login llena; se descarta una peticion.");
            }
        }

        return RedirectToPage(new { sent = "1" });
    }

    private static bool IsPlausibleEmail(string value) =>
        value.Length is >= 3 and <= 254 && MailAddress.TryCreate(value, out _);
}
