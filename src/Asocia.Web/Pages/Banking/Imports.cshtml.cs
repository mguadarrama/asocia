using Asocia.Core.Banking;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Banking;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Banking;

// Historial de importaciones: fecha, quien la hizo, fichero y totales.
[Authorize(Policy = Policies.Treasury)]
public sealed class ImportsModel(
    IBankStatementImporter importer,
    LocalTime clock,
    IStringLocalizer<BankingText> localizer) : PageModel
{
    public IStringLocalizer<BankingText> L => localizer;

    public LocalTime Clock => clock;

    public IReadOnlyList<BankStatementImportRow> Imports { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Imports = await importer.ListImportsAsync(cancellationToken);
    }
}
