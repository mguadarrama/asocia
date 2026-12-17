using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// La sincronización cuota ↔ recibo, en un solo sitio. La usan
// FeeChargeService (al registrar, quitar un pago y anular la cuota) y
// ReceiptService (la API y «Emitir recibos pendientes»), siempre dentro
// de la transacción de quien llama cuando la hay: guarda con
// SaveChanges pero nunca abre ni confirma una transacción ajena.
//
// Reglas (ver IReceiptService):
// - cuota pagada del todo y sin recibo emitido → se emite, salvo que el
//   anterior se anulara a mano y la cuota siga pagada desde entonces;
// - al quitar un pago, si la cuota deja de estar pagada del todo (o está
//   anulada), el recibo emitido se anula; si sigue pagada con otros
//   pagos, no se toca nada.
internal static class ReceiptSynchronizer
{
    public static async Task SyncAfterPaymentRecordedAsync(
        AsociaDbContext db, TimeProvider time, int chargeId, CancellationToken ct)
    {
        var charge = await LoadChargeAsync(db, chargeId, ct);
        if (charge is null)
        {
            return;
        }

        var receipts = await LoadReceiptsAsync(db, chargeId, ct);
        var now = time.GetUtcNow().UtcDateTime;

        if (!IsFullyPaid(charge))
        {
            AnnulIssued(receipts, now);
            ClearBlocks(receipts);
            await db.SaveChangesAsync(ct);
            return;
        }

        if (receipts.Any(r => r.Status == ReceiptStatus.Issued)
            || receipts.Any(r => r.Status == ReceiptStatus.Cancelled && r.BlocksAutoReissue))
        {
            return;
        }

        var settings = await LoadSettingsAsync(db, ct);
        var issueDate = LocalDate(now, settings);
        var sequence = await NextSequenceAsync(db, issueDate.Year, ct);

        // Si había anulaciones pendientes de guardar (por ejemplo al
        // reemitir tras una anulación), se guardan antes de insertar el
        // recibo nuevo para no chocar con el índice único de emitido.
        await db.SaveChangesAsync(ct);
        db.Receipts.Add(BuildReceipt(charge, settings, now, issueDate, sequence));
        await db.SaveChangesAsync(ct);
    }

    public static async Task SyncAfterPaymentRemovedAsync(
        AsociaDbContext db, TimeProvider time, int chargeId, CancellationToken ct)
    {
        var charge = await LoadChargeAsync(db, chargeId, ct);
        if (charge is null)
        {
            return;
        }

        // Sigue pagada del todo con otros pagos: el recibo no se anula
        // (tampoco se emite uno nuevo: quitar un pago no emite).
        if (IsFullyPaid(charge))
        {
            return;
        }

        var receipts = await LoadReceiptsAsync(db, chargeId, ct);
        var now = time.GetUtcNow().UtcDateTime;
        AnnulIssued(receipts, now);

        // La cuota dejó de estar pagada: la próxima vez que se pague del
        // todo saldrá recibo nuevo, aunque el anterior se anulara a mano.
        ClearBlocks(receipts);
        await db.SaveChangesAsync(ct);
    }

    // «Emitir recibos pendientes»: primero anula los recibos emitidos de
    // cuotas que ya no están pagadas (o están anuladas) y después emite
    // uno por cada cuota pagada del todo sin recibo emitido, en orden de
    // cuota. Emite también cuando el anterior se anuló a mano. Devuelve
    // cuántos ha emitido. Idempotente.
    public static async Task<int> EmitPendingAsync(
        AsociaDbContext db, TimeProvider time, CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var receipts = await db.Receipts.ToListAsync(ct);
        var charges = await db.FeeCharges
            .Include(c => c.Member)
            .Include(c => c.Payments)
            .ToListAsync(ct);

        foreach (var charge in charges)
        {
            if (IsFullyPaid(charge))
            {
                continue;
            }

            AnnulIssued(receipts.Where(r => r.FeeChargeId == charge.Id), now);
            ClearBlocks(receipts.Where(r => r.FeeChargeId == charge.Id));
        }

        // Las anulaciones se guardan antes de emitir los recibos nuevos:
        // así el índice único de emitido por cuota ve ya el estado final.
        await db.SaveChangesAsync(ct);

        var settings = await LoadSettingsAsync(db, ct);
        var issueDate = LocalDate(now, settings);
        var nextSequence = await NextSequenceAsync(db, issueDate.Year, ct);
        var emitted = 0;
        foreach (var charge in charges.OrderBy(c => c.Id))
        {
            if (!IsFullyPaid(charge)
                || receipts.Any(r => r.FeeChargeId == charge.Id && r.Status == ReceiptStatus.Issued))
            {
                continue;
            }

            var receipt = BuildReceipt(charge, settings, now, issueDate, nextSequence++);
            db.Receipts.Add(receipt);
            receipts.Add(receipt);
            emitted++;
        }

        await db.SaveChangesAsync(ct);
        return emitted;
    }

    // Pagada del todo: sin pagos no hay recibo, por mucho que el importe
    // fuera cero (las cuotas no pueden valer cero, pero la copia manda).
    public static bool IsFullyPaid(FeeCharge charge) =>
        charge.CancelledAtUtc is null
        && charge.Payments.Count > 0
        && charge.Payments.Sum(p => p.Amount) >= charge.Amount;

    private static void AnnulIssued(IEnumerable<Receipt> receipts, DateTime now)
    {
        foreach (var receipt in receipts.Where(r => r.Status == ReceiptStatus.Issued))
        {
            receipt.Status = ReceiptStatus.Cancelled;
            receipt.CancelledAtUtc = now;
            receipt.CancelReason = ReceiptCancelReasons.PaymentRemoved;
            receipt.BlocksAutoReissue = false;
        }
    }

    private static void ClearBlocks(IEnumerable<Receipt> receipts)
    {
        foreach (var receipt in receipts)
        {
            receipt.BlocksAutoReissue = false;
        }
    }

    private static async Task<FeeCharge?> LoadChargeAsync(
        AsociaDbContext db, int chargeId, CancellationToken ct) =>
        await db.FeeCharges
            .Include(c => c.Member)
            .Include(c => c.Payments)
            .FirstOrDefaultAsync(c => c.Id == chargeId, ct);

    private static Task<List<Receipt>> LoadReceiptsAsync(
        AsociaDbContext db, int chargeId, CancellationToken ct) =>
        db.Receipts.Where(r => r.FeeChargeId == chargeId).ToListAsync(ct);

    private static Task<AssociationSettings?> LoadSettingsAsync(
        AsociaDbContext db, CancellationToken ct) =>
        db.AssociationSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == 1, ct);

    private static async Task<int> NextSequenceAsync(
        AsociaDbContext db, int year, CancellationToken ct)
    {
        var max = await db.Receipts
            .Where(r => r.Year == year)
            .MaxAsync(r => (int?)r.Sequence, ct);
        return (max ?? 0) + 1;
    }

    // El año del número es el de la fecha de emisión en la asociación
    // (Ajustes → zona horaria), no el de la fecha UTC. IssuedAtUtc se
    // sigue guardando en UTC.
    private static DateOnly LocalDate(DateTime utc, AssociationSettings? settings)
    {
        // Si todavía no hay fila de ajustes, la zona por defecto de la
        // asociación es la misma que ofrece Ajustes (Europe/Madrid).
        var zone = AssociationTimeZone.Resolve(settings?.TimeZoneId ?? AssociationTimeZones.Pinned);
        var utcKind = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcKind, zone));
    }

    private static Receipt BuildReceipt(
        FeeCharge charge,
        AssociationSettings? settings,
        DateTime now,
        DateOnly issueDate,
        int sequence)
    {
        var payments = charge.Payments
            .OrderBy(p => p.PaidOn)
            .ThenBy(p => p.Id)
            .ToList();
        var last = payments[^1];

        return new Receipt
        {
            Number = $"{issueDate.Year:D4}-{sequence:D4}",
            Year = issueDate.Year,
            Sequence = sequence,
            FeeChargeId = charge.Id,
            MemberId = charge.MemberId,
            Status = ReceiptStatus.Issued,
            IssuedAtUtc = now,
            EntityName = settings?.Name ?? "",
            EntityTaxId = settings?.TaxId,
            MemberName = charge.Member?.FullName ?? "",
            MemberNumber = charge.Member?.MemberNumber,
            MemberNationalId = charge.Member?.NationalId,
            Concept = charge.Concept,
            PeriodStart = charge.PeriodStart,
            PeriodEnd = charge.PeriodEnd,
            Amount = charge.Amount,
            PaidOn = last.PaidOn,
            PaymentMethod = last.Method,
            PaymentsDetail = string.Join(
                "\n",
                payments.Select(p => string.Join(
                    "|",
                    p.PaidOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    p.Method.ToString(),
                    p.Amount.ToString(CultureInfo.InvariantCulture)))),
            Culture = NormalizeCulture(charge.Member?.PreferredCulture, settings?.DefaultCulture),
        };
    }

    private static string NormalizeCulture(string? culture, string? fallback)
    {
        var value = culture?.Trim().ToLowerInvariant() ?? "";
        if (value.StartsWith("ca", StringComparison.Ordinal))
        {
            return "ca";
        }

        if (value.StartsWith("es", StringComparison.Ordinal))
        {
            return "es";
        }

        value = fallback?.Trim().ToLowerInvariant() ?? "";
        return value.StartsWith("ca", StringComparison.Ordinal) ? "ca" : "es";
    }
}
