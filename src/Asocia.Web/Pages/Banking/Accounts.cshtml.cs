using Asocia.Core.Banking;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Lista de cuentas con el IBAN enmascarado y cambio de nombre.
[Authorize(Policy = Policies.Treasury)]
public sealed class AccountsModel(
    IBankAccountService accounts,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public IStringLocalizer<BankingText> L => localizer;

    public IReadOnlyList<BankAccountSummary> Accounts { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Accounts = await accounts.ListAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostRenameAsync(
        int id, string displayName, CancellationToken cancellationToken)
    {
        try
        {
            await accounts.RenameAsync(
                new BankAccountRenameCommand(id, displayName), cancellationToken);
        }
        catch (BankAccountException ex) when (ex.Code == BankAccountErrorCode.AccountNotFound)
        {
            return NotFound();
        }
        catch (BankAccountException ex)
        {
            ModelState.AddModelError(
                "displayName",
                ex.Code == BankAccountErrorCode.NameTooLong
                    ? L["Error_NameTooLong"]
                    : L["Error_NameRequired"]);
            Accounts = await accounts.ListAsync(cancellationToken);
            return Page();
        }

        return RedirectToPage();
    }
}
