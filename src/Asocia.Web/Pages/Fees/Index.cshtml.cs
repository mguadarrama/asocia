using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees;

[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    public void OnGet()
    {
    }
}
