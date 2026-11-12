using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages;

public sealed class IndexModel(IStringLocalizer<SharedText> localizer) : PageModel
{
    public IStringLocalizer<SharedText> Localizer => localizer;

    public void OnGet()
    {
    }
}
