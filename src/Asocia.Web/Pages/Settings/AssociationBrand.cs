using Asocia.Core.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Asocia.Web.Pages.Settings;

// Muestra en la cabecera el nombre corto (o el nombre) y el logo de la
// asociación. El layout solo la invoca.
public sealed class AssociationBrand(IAssociationSettingsProvider provider) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var settings = await provider.GetAsync();
        return View(
            "~/Pages/Settings/Components/AssociationBrand/Default.cshtml",
            new BrandModel(
                string.IsNullOrWhiteSpace(settings.ShortName) ? settings.Name : settings.ShortName,
                settings.LogoFileName is not null));
    }

    public sealed record BrandModel(string DisplayName, bool HasLogo);
}
