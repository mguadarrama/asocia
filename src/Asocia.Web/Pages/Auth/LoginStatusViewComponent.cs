using Asocia.Web.Auth;
using Microsoft.AspNetCore.Mvc;

namespace Asocia.Web.Pages.Auth;

// Cabecera: "Entrar" o "Salir" y el nombre del socio.
public sealed class LoginStatusViewComponent(ICurrentMember current) : ViewComponent
{
    public IViewComponentResult Invoke()
    {
        if (current.IsAuthenticated)
        {
            return View(
                "~/Pages/Auth/Components/LoginStatus/Default.cshtml",
                User.Identity?.Name ?? "");
        }

        return View("~/Pages/Auth/Components/LoginStatus/Anonymous.cshtml");
    }
}
