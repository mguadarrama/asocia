using Asocia.Core.Email;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Email;

// Estado de la cola: pendientes, enviados hoy, limite y fallidos.
// Solo muestra destinatario y asunto: nunca el cuerpo (puede llevar un
// enlace magico).
[Authorize(Policies.Admin)]
public sealed class OutboxModel(
    AsociaDbContext db,
    OutboxProcessor processor,
    OutboxSignal signal,
    TimeProvider time,
    LocalTime clock,
    IStringLocalizer<EmailText> localizer) : PageModel
{
    public IStringLocalizer<EmailText> L => localizer;

    public LocalTime Clock => clock;

    public OutboxStats Stats { get; private set; } = new(0, 0, 0, 0);

    public List<FailedRow> Failed { get; private set; } = [];

    [TempData]
    public string? Notice { get; set; }

    public sealed record FailedRow(
        int Id,
        string ToAddress,
        string Subject,
        int Attempts,
        string? LastError,
        DateTime CreatedAtUtc);

    public async Task OnGetAsync(CancellationToken ct)
    {
        Stats = await processor.GetStatsAsync(ct);
        Failed = await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Failed)
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(100)
            .Select(m => new FailedRow(m.Id, m.ToAddress, m.Subject, m.Attempts, m.LastError, m.CreatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostRetryAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var failed = await db.OutboxMessages
            .Where(m => m.Status == OutboxStatus.Failed)
            .ToListAsync(ct);
        foreach (var message in failed)
        {
            message.Status = OutboxStatus.Pending;
            message.Attempts = 0;
            message.NotBeforeUtc = now;
            message.LastError = null;
        }

        await db.SaveChangesAsync(ct);
        signal.Notify();
        Notice = localizer["Outbox_Retried"];
        return RedirectToPage();
    }
}
