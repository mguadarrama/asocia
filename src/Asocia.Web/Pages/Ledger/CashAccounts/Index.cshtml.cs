using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger.CashAccounts;

// Cajas de efectivo de la asociacion. No se borran: se desactivan para no
// romper el historial de apuntes.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(AsociaDbContext db, IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public List<AccountRow> Accounts { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(CancellationToken ct) => await LoadAsync(ct);

    public async Task<IActionResult> OnPostToggleActiveAsync(int id, CancellationToken ct)
    {
        var account = await db.CashAccounts.FindAsync([id], ct);
        if (account is not null)
        {
            account.IsActive = !account.IsActive;
            await db.SaveChangesAsync(ct);
            StatusMessage = L["CashAccounts_Toggled"];
        }

        return RedirectToPage("/Ledger/CashAccounts/Index");
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var accounts = await db.CashAccounts
            .AsNoTracking()
            .OrderBy(a => a.Name)
            .ToListAsync(ct);

        // Una sola consulta para el saldo de todas las cajas.
        var sums = await db.CashEntries
            .AsNoTracking()
            .GroupBy(e => e.CashAccountId)
            .Select(g => new { CashAccountId = g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(r => r.CashAccountId, r => r.Sum, ct);

        Accounts = accounts
            .Select(a => new AccountRow(
                a,
                a.OpeningBalance + sums.GetValueOrDefault(a.Id)))
            .ToList();
    }

    public sealed record AccountRow(CashAccount Account, decimal Balance);
}
