using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Lista de movimientos de una cuenta, con filtros y paginacion.
[Authorize(Policy = Policies.Treasury)]
public sealed class IndexModel(AsociaDbContext db, IStringLocalizer<BankingText> localizer) : PageModel
{
    public const int PageSize = 100;

    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public string? From { get; private set; }

    public string? To { get; private set; }

    public string Kind { get; private set; } = "all";

    public string? Status { get; private set; }

    public string? Query { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    public List<BankTransaction> Transactions { get; private set; } = [];

    public async Task OnGetAsync(
        int? accountId,
        string? from,
        string? to,
        string? kind,
        string? status,
        string? q,
        int? page,
        CancellationToken cancellationToken)
    {
        Accounts = await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(cancellationToken);

        AccountId = accountId ?? Accounts.FirstOrDefault()?.Id;
        From = from;
        To = to;
        Kind = kind is "income" or "expense" ? kind : "all";
        Status = Enum.TryParse<BankTransactionStatus>(status, out _ ) ? status : null;
        Query = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        PageNumber = Math.Max(1, page ?? 1);

        if (AccountId is null)
        {
            return;
        }

        var query = db.BankTransactions.AsNoTracking().Where(t => t.BankAccountId == AccountId);

        if (DateOnly.TryParse(From, out var fromDate))
        {
            query = query.Where(t => t.BookingDate >= fromDate);
        }

        if (DateOnly.TryParse(To, out var toDate))
        {
            query = query.Where(t => t.BookingDate <= toDate);
        }

        query = Kind switch
        {
            "income" => query.Where(t => t.Amount > 0),
            "expense" => query.Where(t => t.Amount < 0),
            _ => query,
        };

        if (Status is not null)
        {
            var parsed = Enum.Parse<BankTransactionStatus>(Status);
            query = query.Where(t => t.Status == parsed);
        }

        if (Query is not null)
        {
            query = query.Where(t => t.Movement.Contains(Query) || t.Details.Contains(Query));
        }

        var total = await query.CountAsync(cancellationToken);
        PageCount = Math.Max(1, (total + PageSize - 1) / PageSize);
        PageNumber = Math.Min(PageNumber, PageCount);

        Transactions = await query
            .OrderByDescending(t => t.BookingDate)
            .ThenByDescending(t => t.Id)
            .Skip((PageNumber - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);
    }
}
