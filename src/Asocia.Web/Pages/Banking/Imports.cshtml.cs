using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Historial de importaciones: fecha, quien la hizo, fichero y totales.
[Authorize(Policy = Policies.Treasury)]
public sealed class ImportsModel(
    AsociaDbContext db,
    LocalTime clock,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public IStringLocalizer<BankingText> L => localizer;

    public LocalTime Clock => clock;

    public List<ImportRow> Imports { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Imports = await db.BankStatementImports
            .AsNoTracking()
            .OrderByDescending(i => i.ImportedAtUtc)
            .Select(i => new ImportRow(
                i.ImportedAtUtc,
                i.OriginalFileName,
                db.Members.Where(m => m.Id == i.ImportedByMemberId).Select(m => m.FullName).FirstOrDefault(),
                i.BankAccount!.DisplayName,
                i.TotalRows,
                i.NewRows,
                i.DuplicateRows,
                i.SkippedBeforeDate,
                i.SkippedAfterDate))
            .ToListAsync(cancellationToken);
    }

    public sealed record ImportRow(
        DateTime ImportedAtUtc,
        string FileName,
        string? ImportedBy,
        string Account,
        int TotalRows,
        int NewRows,
        int DuplicateRows,
        int SkippedBeforeDate,
        int SkippedAfterDate);
}
