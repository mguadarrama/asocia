using System.Globalization;
using Asocia.Core.Common;

namespace Asocia.Core.Fees;

// La sincronización cuota ↔ recibo, en un solo sitio. La usan
// FeeChargeService (al registrar y al quitar un pago) y ReceiptService
// (la API, «Emitir recibos pendientes» y los módulos que quitan pagos por
// su cuenta), siempre dentro de la transacción de quien llama: guarda con
// IUnitOfWork.SaveChangesAsync pero nunca abre ni confirma una transacción.
//
// La numeración es correlativa por año y sin huecos: el siguiente número
// se lee (IReceiptRepository.NextSequenceAsync) dentro de esa transacción,
// que en SQLite es de escritura desde el principio.
//
// Reglas (ver IReceiptService):
// - cuota pagada del todo y sin recibo emitido → se emite, salvo que el
//   anterior se anulara a mano y la cuota siga pagada desde entonces;
// - al quitar un pago, si la cuota deja de estar pagada del todo (o está
//   anulada), el recibo emitido se anula; si sigue pagada con otros
//   pagos, no se toca nada.
public sealed class ReceiptSynchronizer(
    IFeeChargeRepository charges,
    IReceiptRepository receipts,
    IReceiptIssuerProvider issuer,
    IUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task SyncAfterPaymentRecordedAsync(int chargeId, CancellationToken ct)
    {
        var charge = await charges.FindWithMemberAsync(chargeId, ct);
        if (charge is null)
        {
            return;
        }

        var list = await receipts.ListByChargeAsync(chargeId, ct);
        var now = time.GetUtcNow().UtcDateTime;

        if (!IsFullyPaid(charge))
        {
            AnnulIssued(list, now);
            ClearBlocks(list);
            await unitOfWork.SaveChangesAsync(ct);
            return;
        }

        if (list.Any(r => r.Status == ReceiptStatus.Issued)
            || list.Any(r => r.Status == ReceiptStatus.Cancelled && r.BlocksAutoReissue))
        {
            return;
        }

        var current = await issuer.GetAsync(now, ct);
        var sequence = await receipts.NextSequenceAsync(current.IssuedOn.Year, ct);

        // Si había anulaciones pendientes de guardar (por ejemplo al
        // reemitir tras una anulación), se guardan antes de insertar el
        // recibo nuevo para no chocar con el índice único de emitido.
        await unitOfWork.SaveChangesAsync(ct);
        receipts.Add(BuildReceipt(charge, current, now, sequence));
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SyncAfterPaymentRemovedAsync(int chargeId, CancellationToken ct)
    {
        var charge = await charges.FindWithMemberAsync(chargeId, ct);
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

        var list = await receipts.ListByChargeAsync(chargeId, ct);
        AnnulIssued(list, time.GetUtcNow().UtcDateTime);

        // La cuota dejó de estar pagada: la próxima vez que se pague del
        // todo saldrá recibo nuevo, aunque el anterior se anulara a mano.
        ClearBlocks(list);
        await unitOfWork.SaveChangesAsync(ct);
    }

    // «Emitir recibos pendientes»: primero anula los recibos emitidos de
    // cuotas que ya no están pagadas (o están anuladas) y después emite
    // uno por cada cuota pagada del todo sin recibo emitido, en orden de
    // cuota. Emite también cuando el anterior se anuló a mano. Devuelve
    // cuántos ha emitido. Idempotente.
    public async Task<int> EmitPendingAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var all = (await receipts.ListAllAsync(ct)).ToList();
        var allCharges = await charges.ListWithMemberAsync(ct);

        foreach (var charge in allCharges)
        {
            if (IsFullyPaid(charge))
            {
                continue;
            }

            AnnulIssued(all.Where(r => r.FeeChargeId == charge.Id), now);
            ClearBlocks(all.Where(r => r.FeeChargeId == charge.Id));
        }

        // Las anulaciones se guardan antes de emitir los recibos nuevos:
        // así el índice único de emitido por cuota ve ya el estado final.
        await unitOfWork.SaveChangesAsync(ct);

        var current = await issuer.GetAsync(now, ct);
        var nextSequence = await receipts.NextSequenceAsync(current.IssuedOn.Year, ct);
        var emitted = 0;
        foreach (var charge in allCharges.OrderBy(c => c.Id))
        {
            if (!IsFullyPaid(charge)
                || all.Any(r => r.FeeChargeId == charge.Id && r.Status == ReceiptStatus.Issued))
            {
                continue;
            }

            var receipt = BuildReceipt(charge, current, now, nextSequence++);
            receipts.Add(receipt);
            all.Add(receipt);
            emitted++;
        }

        await unitOfWork.SaveChangesAsync(ct);
        return emitted;
    }

    // Pagada del todo: sin pagos no hay recibo, por mucho que el importe
    // fuera cero (las cuotas no pueden valer cero, pero la copia manda).
    public static bool IsFullyPaid(FeeCharge charge)
    {
        ArgumentNullException.ThrowIfNull(charge);
        return charge.CancelledAtUtc is null
            && charge.Payments.Count > 0
            && charge.PaidAmount() >= charge.Amount;
    }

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

    private static Receipt BuildReceipt(
        FeeCharge charge,
        ReceiptIssuer issuer,
        DateTime now,
        int sequence)
    {
        var payments = charge.Payments
            .OrderBy(p => p.PaidOn)
            .ThenBy(p => p.Id)
            .ToList();
        var last = payments[^1];
        var year = issuer.IssuedOn.Year;

        return new Receipt
        {
            Number = $"{year:D4}-{sequence:D4}",
            Year = year,
            Sequence = sequence,
            FeeChargeId = charge.Id,
            MemberId = charge.MemberId,
            Status = ReceiptStatus.Issued,
            IssuedAtUtc = now,
            EntityName = issuer.EntityName,
            EntityTaxId = issuer.EntityTaxId,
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
            Culture = NormalizeCulture(charge.Member?.PreferredCulture, issuer.DefaultCulture),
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
