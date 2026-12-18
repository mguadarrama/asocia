using Asocia.Core.Common;

namespace Asocia.Core.Fees;

// Caso de uso de los recibos: la sincronización con los pagos y la emisión
// pendiente (con ReceiptSynchronizer) y la anulación manual. Cada escritura
// va en una transacción de IUnitOfWork; si quien llama ya tiene una abierta
// (Banking, Ledger o FeeChargeService), es «de paso» y manda la de fuera.
// Las lecturas se reenvían a IReceiptQueryService.
public sealed class ReceiptService(
    ReceiptSynchronizer synchronizer,
    IReceiptRepository receipts,
    IReceiptQueryService queries,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IReceiptService
{
    public async Task SyncAfterPaymentRecordedAsync(int chargeId, CancellationToken ct = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await synchronizer.SyncAfterPaymentRecordedAsync(chargeId, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task SyncAfterPaymentRemovedAsync(int chargeId, CancellationToken ct = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await synchronizer.SyncAfterPaymentRemovedAsync(chargeId, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<int> EmitPendingAsync(CancellationToken ct = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var emitted = await synchronizer.EmitPendingAsync(ct);
        await transaction.CommitAsync(ct);
        return emitted;
    }

    public Task<ReceiptInfo?> GetByChargeAsync(int chargeId, CancellationToken ct = default) =>
        queries.GetByChargeAsync(chargeId, ct);

    public Task<ReceiptInfo?> GetByIdAsync(int receiptId, CancellationToken ct = default) =>
        queries.GetByIdAsync(receiptId, ct);

    public Task<ReceiptDetails?> GetDetailsAsync(int receiptId, CancellationToken ct = default) =>
        queries.GetDetailsAsync(receiptId, ct);

    public async Task CancelAsync(ReceiptCancelCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var reason = FeeRules.CleanReceiptCancelReason(command.Reason);
        var receipt = await receipts.FindAsync(command.ReceiptId, ct)
            ?? throw new KeyNotFoundException($"No existe el recibo {command.ReceiptId}.");
        receipt.CancelManually(reason, time.GetUtcNow().UtcDateTime);

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
