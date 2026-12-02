using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Fees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Fees.Charges;

// Cuotas y pagos de un socio. La ficha de socios (tarea 012) no se toca;
// esta pagina la reutilizara la fase 3 para el area del socio.
[Authorize(Policy = Policies.Treasury)]
public sealed class ByMemberModel(
    IMemberDirectoryService members,
    IFeeChargeQueryService query,
    IStringLocalizer<FeesText> localizer) : PageModel
{
    public IStringLocalizer<FeesText> L => localizer;

    public MemberSummary? Member { get; private set; }

    public List<FeeChargeItem> Rows { get; private set; } = [];

    public decimal TotalPending { get; private set; }

    public async Task<IActionResult> OnGetAsync(int memberId, CancellationToken ct)
    {
        Member = await members.GetMemberAsync(memberId, ct);
        if (Member is null)
        {
            return NotFound();
        }

        var charges = await query.GetByMemberAsync(memberId, ct);
        Rows = [.. charges.Rows];
        TotalPending = charges.TotalPending;
        return Page();
    }
}
