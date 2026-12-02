using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Ledger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Ledger;

// Clasificar gastos pendientes y ingresos marcados como «No es cuota».
// Cada tarjeta se clasifica con htmx sin recargar (el parcial sustituye la
// tarjeta); sin JavaScript el formulario hace POST normal y redirige (PRG).
// La cola y las sugerencias las prepara ILedgerMovementQueryService.
[Authorize(Policy = Policies.Treasury)]
public sealed class ClassifyModel(
    ILedgerMovementQueryService movements,
    ICategorizationService categorization,
    ILedgerCategoryService categories,
    ICurrentMember current,
    IStringLocalizer<LedgerText> localizer) : PageModel
{
    public IStringLocalizer<LedgerText> L => localizer;

    public IReadOnlyList<BankAccountOption> Accounts { get; private set; } = [];

    public int? AccountId { get; private set; }

    public string KindFilter { get; private set; } = "all";

    public List<Card> Rows { get; private set; } = [];

    public int TotalPending { get; private set; }

    // Pendientes con sugerencia en toda la instalacion: es lo que clasifica
    // «Aplicar todas las sugerencias».
    public int SuggestedCount { get; private set; }

    public int PageNumber { get; private set; } = 1;

    public int PageCount { get; private set; } = 1;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        await LoadAsync(accountId, kind, pageNumber, ct);
    }

    public async Task<IActionResult> OnPostClassifyAsync(
        int transactionId,
        int categoryId,
        RuleScope learn,
        int? accountId,
        string? kind,
        int? pageNumber,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        try
        {
            await categorization.ClassifyAsync(transactionId, categoryId, learn, reviewer.Value, ct);
        }
        catch (CategorizationException ex)
        {
            return await FailedAsync(transactionId, accountId, kind, pageNumber, FriendlyError(ex), ct);
        }
        catch (Exception ex) when (ex is DbUpdateException || ex is InvalidOperationException)
        {
            return await FailedAsync(transactionId, accountId, kind, pageNumber, L["Classify_Error_Unexpected"], ct);
        }

        var category = await categories.GetAsync(categoryId, ct);
        var categoryName = category?.Name ?? "";

        if (IsHtmx())
        {
            return Partial("_ClassifyDone", new Done(
                transactionId, categoryName, accountId, NormalizeKind(kind), pageNumber ?? 1));
        }

        StatusMessage = string.Format(L["Classify_Done"], categoryName);
        return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
    }

    public async Task<IActionResult> OnPostUndoAsync(
        int transactionId, int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        try
        {
            await categorization.UnclassifyAsync(transactionId, ct);
        }
        catch (CategorizationException ex)
        {
            return await FailedAsync(transactionId, accountId, kind, pageNumber, FriendlyError(ex), ct);
        }

        if (IsHtmx())
        {
            await LoadAsync(accountId, kind, pageNumber, ct);
            var card = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
            if (card is null)
            {
                return BadRequest();
            }

            return Partial("_ClassifyCard", card);
        }

        return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
    }

    public async Task<IActionResult> OnPostApplyAllAsync(
        int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return Challenge();
        }

        var count = await categorization.ApplySuggestionsAsync(reviewer.Value, ct);
        StatusMessage = string.Format(L["Classify_ApplyAll_Done"], count);
        return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
    }

    public string FriendlyError(CategorizationException ex) => ex.Code switch
    {
        CategorizationErrorCode.TransactionNotClassifiable => L["Classify_Error_NotClassifiable"],
        CategorizationErrorCode.CategoryKindMismatch => L["Classify_Error_KindMismatch"],
        CategorizationErrorCode.CategoryInactive => L["Classify_Error_Inactive"],
        _ => L["Classify_Error_NotFound"],
    };

    private async Task LoadAsync(int? accountId, string? kind, int? pageNumber, CancellationToken ct)
    {
        var queue = await movements.GetClassificationQueueAsync(
            new ClassificationQueueQuery(accountId, kind, pageNumber), ct);

        Accounts = queue.Accounts;
        AccountId = queue.AccountId;
        KindFilter = queue.Kind;
        TotalPending = queue.TotalPending;
        SuggestedCount = queue.SuggestedCount;
        PageNumber = queue.PageNumber;
        PageCount = queue.PageCount;
        Rows = queue.Cards
            .Select(card => new Card(
                card.Transaction,
                card.Suggested,
                card.Categories,
                card.DetailsEmpty,
                AccountId,
                KindFilter,
                PageNumber))
            .ToList();
    }

    private async Task<IActionResult> FailedAsync(
        int transactionId,
        int? accountId,
        string? kind,
        int? pageNumber,
        string message,
        CancellationToken ct)
    {
        await LoadAsync(accountId, kind, pageNumber, ct);
        var card = Rows.FirstOrDefault(r => r.Transaction.Id == transactionId);
        if (card is null)
        {
            // El movimiento ya no esta pendiente (doble envio): se avisa sin
            // romper la pagina.
            ErrorMessage = message;
            return RedirectToPage("/Ledger/Classify", new { accountId, kind = NormalizeKind(kind) == "all" ? null : kind, pageNumber });
        }

        var failed = card with { Error = message };
        if (IsHtmx())
        {
            return Partial("_ClassifyCard", failed);
        }

        Rows[Rows.IndexOf(card)] = failed;
        return Page();
    }

    private static string NormalizeKind(string? kind) =>
        kind is "expense" or "income" ? kind : "all";

    private bool IsHtmx() =>
        string.Equals(Request.Headers["HX-Request"], "true", StringComparison.OrdinalIgnoreCase);

    public sealed record Card(
        BankMovementItem Transaction,
        LedgerCategoryItem? Suggested,
        IReadOnlyList<LedgerCategoryItem> Categories,
        bool DetailsEmpty,
        int? AccountId,
        string Kind,
        int PageNumber,
        string? Error = null);

    public sealed record Done(
        int TransactionId,
        string CategoryName,
        int? AccountId,
        string Kind,
        int PageNumber);
}
