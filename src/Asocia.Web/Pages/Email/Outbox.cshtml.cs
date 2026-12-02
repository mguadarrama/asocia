using Asocia.Core.Email;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Email;

// Estado de la cola: pendientes, enviados hoy, limite y fallidos.
// Solo muestra destinatario y asunto: nunca el cuerpo (puede llevar un
// enlace magico).
[Authorize(Policies.Admin)]
public sealed class OutboxModel(
    IOutboxService outbox,
    LocalTime clock,
    IStringLocalizer<EmailText> localizer) : PageModel
{
    public IStringLocalizer<EmailText> L => localizer;

    public LocalTime Clock => clock;

    public OutboxStats Stats { get; private set; } = new(0, 0, 0, 0);

    public IReadOnlyList<FailedOutboxMessage> Failed { get; private set; } = [];

    [TempData]
    public string? Notice { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Stats = await outbox.GetStatsAsync(ct);
        Failed = await outbox.ListFailedAsync(ct: ct);
    }

    public async Task<IActionResult> OnPostRetryAsync(CancellationToken ct)
    {
        await outbox.RetryFailedAsync(ct);
        Notice = localizer["Outbox_Retried"];
        return RedirectToPage();
    }
}
