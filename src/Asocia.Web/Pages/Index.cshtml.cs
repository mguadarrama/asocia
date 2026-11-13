using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Pages.Fees.Charges;
using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages;

public sealed class IndexModel(
    AsociaDbContext db,
    ICashBookService cashBook,
    IAuthorizationService authorization,
    TimeProvider timeProvider,
    IStringLocalizer<SharedText> localizer) : PageModel
{
    public IStringLocalizer<SharedText> Localizer => localizer;

    public bool IsTreasurer { get; private set; }

    public bool IsBoard { get; private set; }

    public int PendingCount { get; private set; }

    public int ClassifyPendingCount { get; private set; }

    public string CashBalance { get; private set; } = "";

    public async Task OnGetAsync(CancellationToken ct)
    {
        IsBoard = (await authorization.AuthorizeAsync(User, Policies.Board)).Succeeded;
        IsTreasurer = (await authorization.AuthorizeAsync(User, Policies.Treasury)).Succeeded;
        if (!IsTreasurer)
        {
            return;
        }

        PendingCount = await db.BankTransactions.CountAsync(
            t => t.Status == BankTransactionStatus.Unreviewed && t.Amount > 0, ct);

        ClassifyPendingCount = await db.BankTransactions.CountAsync(
            t => (t.Status == BankTransactionStatus.Unreviewed && t.Amount < 0)
                || (t.Status == BankTransactionStatus.NotAFee && t.Amount > 0), ct);

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        CashBalance = ChargePresentation.Money(await cashBook.GetTotalBalanceAsync(today, ct));
    }
}
