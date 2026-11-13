using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking.Reconciliation;

// Confirma sugerencias, marca no-cuotas e ignorados, y deshace. Cada
// operación abre UNA transacción que envuelve todos los pagos y el cambio
// de estado del movimiento: o se aplica todo o nada. Reutiliza la
// transacción de quien llama si ya hay una (igual que IFeeChargeService).
public sealed class PaymentReconciliationService(
    AsociaDbContext db,
    IFeeChargeService charges,
    IPaymentMatcher matcher,
    TimeProvider time) : IPaymentReconciliationService
{
    public Task ConfirmAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        bool learnAlias,
        int confirmedByMemberId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var plan = await PlanAsync(transactionId, memberId, chargeIds, token);

            foreach (var (chargeId, payAmount) in plan.Payments)
            {
                await charges.RecordPaymentAsync(
                    chargeId,
                    payAmount,
                    plan.Transaction.BookingDate,
                    PaymentMethod.BankTransfer,
                    bankTransactionId: plan.Transaction.Id,
                    recordedByMemberId: confirmedByMemberId,
                    ct: token);
            }

            plan.Transaction.Status = BankTransactionStatus.Matched;
            plan.Transaction.ReviewedByMemberId = confirmedByMemberId;
            plan.Transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(token);

            if (learnAlias)
            {
                await LearnAliasAsync(memberId, plan.Transaction, token);
            }

            return true;
        }, ct);

    public Task<int> ConfirmAllAsync(
        int bankAccountId,
        double minScore,
        int confirmedByMemberId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
            var candidates = await ReconciliationCandidates.LoadAsync(db, today, token);
            var transactions = await db.BankTransactions
                .Where(t => t.BankAccountId == bankAccountId
                    && t.Status == BankTransactionStatus.Unreviewed
                    && t.Amount > 0)
                .OrderBy(t => t.BookingDate)
                .ThenBy(t => t.Id)
                .ToListAsync(token);

            var confirmed = 0;
            foreach (var transaction in transactions)
            {
                var best = matcher.Suggest(transaction, candidates).FirstOrDefault();
                if (best is null || best.Score < minScore || best.FeeChargeIds.Count == 0)
                {
                    continue;
                }

                var plan = await PlanAsync(transaction.Id, best.MemberId, best.FeeChargeIds, token);
                foreach (var (chargeId, payAmount) in plan.Payments)
                {
                    await charges.RecordPaymentAsync(
                        chargeId,
                        payAmount,
                        plan.Transaction.BookingDate,
                        PaymentMethod.BankTransfer,
                        bankTransactionId: plan.Transaction.Id,
                        recordedByMemberId: confirmedByMemberId,
                        ct: token);
                }

                plan.Transaction.Status = BankTransactionStatus.Matched;
                plan.Transaction.ReviewedByMemberId = confirmedByMemberId;
                plan.Transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;
                confirmed++;
            }

            await db.SaveChangesAsync(token);
            return confirmed;
        }, ct);

    public Task MarkNotAFeeAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await LoadReviewableAsync(transactionId, token);
            transaction.Status = BankTransactionStatus.NotAFee;
            transaction.ReviewedByMemberId = reviewedByMemberId;
            transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task IgnoreAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await LoadReviewableAsync(transactionId, token);
            transaction.Status = BankTransactionStatus.Ignored;
            transaction.ReviewedByMemberId = reviewedByMemberId;
            transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task UndoAsync(int transactionId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await db.BankTransactions
                .FirstOrDefaultAsync(t => t.Id == transactionId, token)
                ?? throw new KeyNotFoundException($"No existe el movimiento {transactionId}.");

            var paymentIds = await db.FeePayments
                .Where(p => p.BankTransactionId == transactionId)
                .Select(p => p.Id)
                .ToListAsync(token);
            foreach (var paymentId in paymentIds)
            {
                await charges.RemovePaymentAsync(paymentId, token);
            }

            // No borra los alias aprendidos: lo que la app ya sabe del
            // ordenante sigue valiendo para la próxima vez.
            transaction.Status = BankTransactionStatus.Unreviewed;
            transaction.ReviewedByMemberId = null;
            transaction.ReviewedAtUtc = null;
            await db.SaveChangesAsync(token);
            return true;
        }, ct);

    // Comprueba todo antes de escribir nada: el movimiento está sin revisar
    // y es un ingreso, las deudas existen, son del socio, no están anuladas
    // y tienen pendiente. Reparte el importe en el orden dado (como mucho
    // lo pendiente de cada una); si sobra, da un error claro.
    private async Task<ConfirmPlan> PlanAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct)
            ?? throw new KeyNotFoundException($"No existe el movimiento {transactionId}.");

        if (transaction.Status != BankTransactionStatus.Unreviewed)
        {
            throw new InvalidOperationException($"El movimiento {transactionId} ya está revisado.");
        }

        if (transaction.Amount <= 0)
        {
            throw new InvalidOperationException($"El movimiento {transactionId} no es un ingreso y no se puede emparejar.");
        }

        _ = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        if (chargeIds.Count == 0)
        {
            throw new InvalidOperationException("Hay que indicar al menos una deuda para asignar el ingreso.");
        }

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var payments = new List<(int ChargeId, decimal Amount)>();
        var remaining = transaction.Amount;
        foreach (var chargeId in chargeIds)
        {
            var charge = await db.FeeCharges
                .Include(c => c.Payments)
                .FirstOrDefaultAsync(c => c.Id == chargeId, ct)
                ?? throw new KeyNotFoundException($"No existe la deuda {chargeId}.");

            if (charge.MemberId != memberId)
            {
                throw new InvalidOperationException($"La deuda {chargeId} no es del socio {memberId}.");
            }

            var state = FeeChargeStatusCalculator.Compute(charge, charge.Payments, today);
            if (charge.CancelledAtUtc is not null || state.Status == FeeChargeStatus.Cancelled)
            {
                throw new InvalidOperationException($"La deuda {chargeId} está anulada y no admite pagos.");
            }

            if (state.PendingAmount <= 0)
            {
                throw new InvalidOperationException($"La deuda {chargeId} ya está pagada.");
            }

            var pay = Math.Min(state.PendingAmount, remaining);
            if (pay <= 0)
            {
                throw new InvalidOperationException(
                    $"El importe del movimiento no da para la deuda {chargeId}: sobran deudas en la lista.");
            }

            payments.Add((chargeId, pay));
            remaining -= pay;
        }

        if (remaining > 0)
        {
            var covered = transaction.Amount - remaining;
            throw new FeeOverpaymentException(transaction.Amount, covered);
        }

        return new ConfirmPlan(transaction, payments);
    }

    private async Task<BankTransaction> LoadReviewableAsync(int transactionId, CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct)
            ?? throw new KeyNotFoundException($"No existe el movimiento {transactionId}.");

        if (transaction.Status != BankTransactionStatus.Unreviewed)
        {
            throw new InvalidOperationException($"El movimiento {transactionId} ya está revisado.");
        }

        if (transaction.Amount <= 0)
        {
            throw new InvalidOperationException($"El movimiento {transactionId} no es un ingreso y no se puede emparejar.");
        }

        return transaction;
    }

    // Guarda el texto del ordenante (sin tipos de movimiento ni conceptos)
    // como alias del socio, sin duplicados: la columna Text ya va en
    // minúsculas y el índice único es (MemberId, Text).
    private async Task LearnAliasAsync(int memberId, BankTransaction transaction, CancellationToken ct)
    {
        var alias = PayerTextNormalizer.AliasText(transaction.Movement, transaction.Details);
        if (alias.Length == 0 || alias.Length > 200)
        {
            return;
        }

        var exists = await db.MemberPayerAliases
            .AnyAsync(a => a.MemberId == memberId && a.Text == alias, ct);
        if (!exists)
        {
            db.MemberPayerAliases.Add(new MemberPayerAlias { MemberId = memberId, Text = alias });
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<T> TransactAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await work(ct);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private sealed record ConfirmPlan(BankTransaction Transaction, List<(int ChargeId, decimal Amount)> Payments);
}
