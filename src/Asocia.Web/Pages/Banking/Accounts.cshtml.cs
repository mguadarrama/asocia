using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Lista de cuentas con el IBAN enmascarado y cambio de nombre.
[Authorize(Policy = Policies.Treasury)]
public sealed class AccountsModel(AsociaDbContext db, IStringLocalizer<BankingText> localizer) : PageModel
{
    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Accounts = await LoadAccountsAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostRenameAsync(int id, string displayName, CancellationToken cancellationToken)
    {
        var account = await db.BankAccounts.FindAsync([id], cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        var name = displayName?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            ModelState.AddModelError("displayName", L["Error_NameRequired"]);
        }
        else if (name.Length > 100)
        {
            ModelState.AddModelError("displayName", L["Error_NameTooLong"]);
        }

        if (!ModelState.IsValid)
        {
            Accounts = await LoadAccountsAsync(cancellationToken);
            return Page();
        }

        account.DisplayName = name;
        await db.SaveChangesAsync(cancellationToken);

        return RedirectToPage();
    }

    private async Task<List<BankAccount>> LoadAccountsAsync(CancellationToken cancellationToken) =>
        await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(cancellationToken);
}
