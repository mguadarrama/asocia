using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Fees;

// Lecturas de recibos: el resumen para las listas y los datos copiados
// para el PDF (con el logo actual). Las escrituras están en el caso de uso
// ReceiptService de Core, que reenvía aquí sus lecturas.
public sealed class ReceiptQueryService(
    AsociaDbContext db,
    IAssociationSettingsProvider settings,
    IOptions<AsociaOptions> options) : IReceiptQueryService
{
    public async Task<ReceiptInfo?> GetByChargeAsync(int chargeId, CancellationToken ct = default)
    {
        var receipts = await db.Receipts
            .AsNoTracking()
            .Where(r => r.FeeChargeId == chargeId)
            .ToListAsync(ct);
        var receipt = PickCurrent(receipts);
        return receipt is null ? null : ToInfo(receipt);
    }

    public async Task<ReceiptInfo?> GetByIdAsync(int receiptId, CancellationToken ct = default)
    {
        var receipt = await db.Receipts
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == receiptId, ct);
        return receipt is null ? null : ToInfo(receipt);
    }

    public async Task<ReceiptDetails?> GetDetailsAsync(int receiptId, CancellationToken ct = default)
    {
        var receipt = await db.Receipts
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == receiptId, ct);
        if (receipt is null)
        {
            return null;
        }

        var current = await settings.GetAsync(ct);
        var zone = AssociationTimeZone.Resolve(current.TimeZoneId);

        return new ReceiptDetails(
            receipt.Id,
            receipt.Number,
            receipt.FeeChargeId,
            receipt.Status,
            receipt.IssuedAtUtc,
            LocalDate(receipt.IssuedAtUtc, zone),
            receipt.CancelledAtUtc,
            receipt.CancelledAtUtc is { } cancelledAt
                ? LocalDate(cancelledAt, zone)
                : null,
            receipt.CancelReason,
            IsManualCancellation(receipt),
            receipt.Culture,
            receipt.EntityName,
            receipt.EntityTaxId,
            receipt.MemberId,
            receipt.MemberName,
            receipt.MemberNumber,
            receipt.MemberNationalId,
            receipt.Concept,
            receipt.PeriodStart,
            receipt.PeriodEnd,
            receipt.Amount,
            ParsePayments(receipt),
            await LoadLogoAsync(current, ct));
    }

    // El emitido si lo hay; si no, el último anulado.
    internal static Receipt? PickCurrent(IEnumerable<Receipt> receipts)
    {
        var list = receipts.ToList();
        return list.FirstOrDefault(r => r.Status == ReceiptStatus.Issued)
            ?? list.MaxBy(r => r.Id);
    }

    internal static ReceiptInfo ToInfo(Receipt receipt) =>
        new(
            receipt.Id,
            receipt.Number,
            receipt.Status,
            receipt.IssuedAtUtc,
            receipt.CancelledAtUtc,
            receipt.CancelReason,
            IsManualCancellation(receipt));

    private static bool IsManualCancellation(Receipt receipt) =>
        receipt.Status == ReceiptStatus.Cancelled && receipt.IsManualCancellation;

    private static DateOnly LocalDate(DateTime utc, TimeZoneInfo zone)
    {
        var utcKind = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utcKind, zone));
    }

    private static IReadOnlyList<ReceiptPaymentLine> ParsePayments(Receipt receipt)
    {
        var lines = new List<ReceiptPaymentLine>();
        foreach (var line in receipt.PaymentsDetail.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('|');
            if (parts.Length == 3
                && DateTime.TryParseExact(
                    parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                && Enum.TryParse<PaymentMethod>(parts[1], out var method)
                && decimal.TryParse(parts[2], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            {
                lines.Add(new ReceiptPaymentLine(DateOnly.FromDateTime(parsed), method, amount));
            }
        }

        return lines.Count > 0
            ? lines
            : [new ReceiptPaymentLine(receipt.PaidOn, receipt.PaymentMethod, receipt.Amount)];
    }

    // El logo actual de la entidad, solo PNG/JPEG: MigraDoc no incrusta
    // SVG. Si falta el fichero o es SVG, el PDF sale sin logo.
    private async Task<byte[]?> LoadLogoAsync(AssociationSettings current, CancellationToken ct)
    {
        var fileName = current.LogoFileName;
        if (string.IsNullOrEmpty(fileName) || Path.GetFileName(fileName) != fileName)
        {
            return null;
        }

        var extension = Path.GetExtension(fileName);
        if (!extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
            && !extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = Path.Combine(options.Value.DataPath, "uploads", fileName);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }
}
