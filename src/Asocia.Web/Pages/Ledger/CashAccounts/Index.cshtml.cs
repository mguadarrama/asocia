using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.CashAccounts;

// Cajas de efectivo de la asociacion. No se borran: se desactivan para no
// romper el historial de apuntes. La pagina solo pinta lo que devuelve el
// servicio.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(
    ICashAccountService accounts,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public IReadOnlyList<CashAccountRow> Accounts { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct) =>
        Accounts = await accounts.ListAsync(ct);

    public async Task<IActionResult> OnPostToggleActiveAsync(int id, CancellationToken ct)
    {
        if (await accounts.ToggleActiveAsync(id, ct))
        {
            StatusMessage = L["CashAccounts_Toggled"];
        }

        return RedirectToPage("/Ledger/CashAccounts/Index");
    }
}
