using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Subida de un extracto bancario. El fichero no se guarda en el disco:
// se procesa en memoria y el resultado se muestra en esta misma pagina.
// Los límites suben el tope de buffering a memoria (nunca disco) y el
// tamaño máximo absoluto; el tope de negocio (5 MB, con error traducido)
// lo comprueba el handler con Upload.Length.
[Authorize(Policy = Policies.Treasury)]
[RequestSizeLimit(8 * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 8 * 1024 * 1024, MemoryBufferThreshold = 8 * 1024 * 1024)]
public sealed class ImportModel(
    AsociaDbContext db,
    IBankStatementImporter importer,
    LocalTime clock,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public const long MaxFileBytes = 5 * 1024 * 1024;

    private static readonly string[] AllowedExtensions = [".xls", ".xlsx", ".csv"];

    public IStringLocalizer<BankingText> L => localizer;

    public List<BankAccount> Accounts { get; private set; } = [];

    [BindProperty]
    public IFormFile? Upload { get; set; }

    [BindProperty]
    public int? AccountId { get; set; }

    [BindProperty]
    [DataType(DataType.Date)]
    public DateOnly? FromDate { get; set; }

    [BindProperty]
    [DataType(DataType.Date)]
    public DateOnly? ToDate { get; set; }

    public BankStatementImportResult? Result { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Accounts = await LoadAccountsAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        Accounts = await LoadAccountsAsync(cancellationToken);

        if (Upload is null || Upload.Length == 0)
        {
            ModelState.AddModelError(nameof(Upload), L["Error_NoFile"]);
            return Page();
        }

        if (Upload.Length > MaxFileBytes)
        {
            ModelState.AddModelError(nameof(Upload), L["Error_TooBig"]);
            return Page();
        }

        var extension = Path.GetExtension(Upload.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension, StringComparer.Ordinal))
        {
            ModelState.AddModelError(nameof(Upload), L["Error_BadExtension"]);
            return Page();
        }

        int? memberId = int.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var parsed)
            ? parsed
            : null;

        using var memory = new MemoryStream();
        await Upload.CopyToAsync(memory, cancellationToken);
        memory.Position = 0;

        Result = await importer.ImportAsync(memory, Upload.FileName, AccountId, memberId, cancellationToken, FromDate, ToDate);

        switch (Result.Outcome)
        {
            case BankStatementImportOutcome.AccountRequired:
                ModelState.AddModelError(nameof(AccountId), L["Error_AccountRequired"]);
                break;
            case BankStatementImportOutcome.InvalidDateRange:
                ModelState.AddModelError(nameof(ToDate), L["Error_InvalidDateRange"]);
                break;
            case BankStatementImportOutcome.FormatError:
                ModelState.AddModelError(string.Empty, FormatError(Result));
                break;
        }

        Accounts = await LoadAccountsAsync(cancellationToken);
        return Page();
    }

    public string FormatError(BankStatementImportResult result)
    {
        var detail = L[$"Error_Format_{result.ErrorCode}"].ToString();
        return result.ErrorRow.HasValue
            ? string.Format(L["Error_Format"].ToString(), result.ErrorRow, detail)
            : detail;
    }

    public string FormatDate(DateTime value) => DateText.Format(clock.ToLocal(value));

    private async Task<List<BankAccount>> LoadAccountsAsync(CancellationToken cancellationToken) =>
        await db.BankAccounts.AsNoTracking().OrderBy(a => a.DisplayName).ToListAsync(cancellationToken);
}
