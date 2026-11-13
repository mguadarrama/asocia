using System.ComponentModel.DataAnnotations;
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
// segundo plano. Con ?email= (enlace de una invitación), el email se guarda
// en TempData y se redirige sin parámetros, como hace Verify con el token,
// para que no quede en la URL; el formulario aparece ya relleno.
[AllowAnonymous]
[EnableRateLimiting(AuthModule.MagicLinkPolicy)]
public sealed class LoginModel(
    LoginRequestQueue loginRequests,
    ILogger<LoginModel> logger) : PageModel
{
    private const string EmailKey = "LoginEmail";

    // El vacío se rechaza con mensaje traducido ([Required]); el formato
    // inválido sigue redirigiendo igual que los demás (sin revelar nada),
    // como exige el test de anti-enumeración del login.
    [BindProperty]
    [Required(ErrorMessage = "Validation_Required")]
    [Display(Name = "Email")]
    public string Email { get; set; } = "";

    public bool Sent { get; private set; }

    public IActionResult OnGet(string? email = null, string? sent = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }

        // La invitación trae el email en la URL: se guarda en TempData y se
        // redirige a /Auth/Login sin parámetros para que no quede en la URL
        // (ni en el historial ni en el selector de idioma).
        if (!string.IsNullOrWhiteSpace(email))
        {
            TempData[EmailKey] = email.Trim();
            return RedirectToPage(new { sent });
        }

        Email = TempData[EmailKey] as string ?? "";
        Sent = sent == "1";
        return Page();
    }

    public IActionResult OnPost()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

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
