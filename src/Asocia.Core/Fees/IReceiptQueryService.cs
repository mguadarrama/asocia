namespace Asocia.Core.Fees;

// Lecturas de recibos (adaptador de lectura en Infrastructure). El caso de
// uso ReceiptService las reenvía tal cual.
public interface IReceiptQueryService
{
    Task<ReceiptInfo?> GetByChargeAsync(int chargeId, CancellationToken ct = default);

    Task<ReceiptInfo?> GetByIdAsync(int receiptId, CancellationToken ct = default);

    Task<ReceiptDetails?> GetDetailsAsync(int receiptId, CancellationToken ct = default);
}
