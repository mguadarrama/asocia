using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Pages.Fees.Charges;
using Asocia.Web.Pages.Ledger;
using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages;

// Inicio como panel: saludo con la fecha, las cifras del dia del tesorero
// (banco, caja e imports pendientes), los ultimos movimientos y las tareas.
// Todo se carga con un numero fijo de consultas, sin una por movimiento.
public sealed class IndexModel(
    AsociaDbContext db,
    ICashBookService cashBook,
    IAuthorizationService authorization,
    ICurrentMember currentMember,
    TimeProvider timeProvider,
    IStringLocalizer<SharedText> localizer) : PageModel
{
    public IStringLocalizer<SharedText> Localizer => localizer;

    public bool IsTreasurer { get; private set; }

    public bool IsBoard { get; private set; }

    // Saludo «Hola, {nombre}»; vacio si la persona no ha iniciado sesion.
    public string Greeting { get; private set; } = "";

    public bool HasGreeting => Greeting.Length > 0;

    public string TodayText { get; private set; } = "";

    public int PendingCount { get; private set; }

    public int ClassifyPendingCount { get; private set; }

    // Socios con alguna cuota vencida y sin pagar del todo.
    public int DebtorCount { get; private set; }

    public string BankBalance { get; private set; } = ChargePresentation.Money(0);

    // Fecha del ultimo movimiento importado mas reciente de cualquier cuenta.
    public string? LastBankMovementDate { get; private set; }

    public string CashBalance { get; private set; } = ChargePresentation.Money(0);

    public List<LatestMovementRow> Latest { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        TodayText = DateText.Format(today);

        if (currentMember.MemberId is { } memberId)
        {
            var firstName = await db.Members
                .AsNoTracking()
                .Where(m => m.Id == memberId)
                .Select(m => m.FirstName)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(firstName))
            {
                Greeting = string.Format(localizer["Home_Greeting"].Value, firstName);
            }
        }

        IsBoard = (await authorization.AuthorizeAsync(User, Policies.Board)).Succeeded;
        IsTreasurer = (await authorization.AuthorizeAsync(User, Policies.Treasury)).Succeeded;
        if (!IsTreasurer)
        {
            return;
        }

        await LoadBankAsync(ct);

        CashBalance = ChargePresentation.Money(await cashBook.GetTotalBalanceAsync(today, ct));

        PendingCount = await db.BankTransactions.CountAsync(
            t => t.Status == BankTransactionStatus.Unreviewed && t.Amount > 0, ct);

        ClassifyPendingCount = await db.BankTransactions.CountAsync(
            t => (t.Status == BankTransactionStatus.Unreviewed && t.Amount < 0)
                || (t.Status == BankTransactionStatus.NotAFee && t.Amount > 0), ct);

        // Mismo criterio que «Quien debe que»: cuotas no anuladas ya vencidas
        // a las que les falta algun pago, contando socios distintos.
        DebtorCount = await db.FeeCharges
            .AsNoTracking()
            .Where(c => c.CancelledAtUtc == null
                && c.DueDate <= today
                && c.Amount > (c.Payments.Sum(p => (decimal?)p.Amount) ?? 0m)
                // Las cuentas técnicas no son socios: no cuentan como deudores.
                && !c.Member!.IsSystemAccount)
            .Select(c => c.MemberId)
            .Distinct()
            .CountAsync(ct);

        await LoadLatestAsync(ct);
    }

    // Saldo de cada cuenta: el movimiento que cierra su ultimo dia importado,
    // segun la cadena de saldos (el extracto viene del mas reciente al mas
    // antiguo, asi que el Id no dice cual va ultimo dentro del dia). Una sola
    // consulta para todas las cuentas, sin una por cuenta ni por fila.
    private async Task LoadBankAsync(CancellationToken ct)
    {
        var lastDates = db.BankTransactions
            .AsNoTracking()
            .GroupBy(t => t.BankAccountId)
            .Select(g => new
            {
                BankAccountId = g.Key,
                BookingDate = g.Max(t => t.BookingDate),
            });

        var lastDayTransactions = await (
            from transaction in db.BankTransactions.AsNoTracking()
            join last in lastDates
                on new { transaction.BankAccountId, transaction.BookingDate }
                equals new { last.BankAccountId, last.BookingDate }
            select transaction)
            .ToListAsync(ct);

        var closingPerAccount = lastDayTransactions
            .GroupBy(t => t.BankAccountId)
            .Select(accountDay =>
            {
                var ordered = BalanceChain.Order(accountDay, out _, out _);
                var closing = ordered[^1];
                return new { closing.BookingDate, closing.Balance };
            })
            .ToList();

        var total = closingPerAccount
            .Where(c => c.Balance.HasValue)
            .Sum(c => c.Balance!.Value);

        BankBalance = ChargePresentation.Money(total);
        LastBankMovementDate = closingPerAccount.Count == 0
            ? null
            : DateText.Format(closingPerAccount.Max(c => c.BookingDate));
    }

    private async Task LoadLatestAsync(CancellationToken ct)
    {
        var transactions = await db.BankTransactions
            .AsNoTracking()
            .OrderByDescending(t => t.BookingDate)
            .ThenByDescending(t => t.Id)
            .Take(5)
            .ToListAsync(ct);

        if (transactions.Count == 0)
        {
            return;
        }

        var ids = transactions.Select(t => t.Id).ToList();
        var paymentsByTransaction = await MovementAssignment.LoadPaymentsAsync(db, ids, ct);

        var categoryIds = transactions
            .Where(t => t.CategoryId.HasValue)
            .Select(t => t.CategoryId!.Value)
            .Distinct()
            .ToList();

        var categories = await db.LedgerCategories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var culture = CultureInfo.CurrentCulture;
        Latest = transactions
            .Select(transaction =>
            {
                LatestAssignedMember? member = null;
                string? coverage = null;
                if (paymentsByTransaction.TryGetValue(transaction.Id, out var transactionPayments)
                    && transactionPayments.Count > 0)
                {
                    var first = transactionPayments[0];
                    member = new LatestAssignedMember(
                        first.MemberId,
                        first.Alias,
                        $"{first.FirstName} {first.LastName}".Trim());
                    coverage = MovementAssignment.CoverageLabel(
                        transactionPayments.Select(p => p.Concept).ToList(), culture);
                }

                LedgerCategory? category = null;
                if (transaction.CategoryId is { } categoryId)
                {
                    categories.TryGetValue(categoryId, out category);
                }

                return new LatestMovementRow(transaction, member, coverage, category);
            })
            .ToList();
    }

    public sealed record LatestAssignedMember(int MemberId, string? Alias, string FullName);

    public sealed record LatestMovementRow(
        BankTransaction Transaction,
        LatestAssignedMember? Member,
        string? Coverage,
        LedgerCategory? Category);
}
