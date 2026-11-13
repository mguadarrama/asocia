using Asocia.Core.Settings;
using Microsoft.AspNetCore.Localization;

namespace Asocia.Web.Localization;

// Ultimo recurso (detras de la cookie y la cabecera): la cultura por
// defecto de la asociacion, que sabe el IAssociationSettingsProvider.
public sealed class AssociationSettingsCultureProvider(IAssociationSettingsProvider settings) : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var culture = settings.GetAsync().GetAwaiter().GetResult().DefaultCulture;
        ProviderCultureResult? result = new(culture, culture);
        return Task.FromResult<ProviderCultureResult?>(result);
    }
}
