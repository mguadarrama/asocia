using Asocia.Core.Banking;
using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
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
    MatchingWeights weights,
    IRecurringFeeService recurring,
    TimeProvider time,
    IReceiptService receipts) : IPaymentReconciliationService
{
    public Task ConfirmAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        bool learnAlias,
        int confirmedByMemberId,
        bool allowOverpayment = false,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var plan = await PlanAsync(transactionId, memberId, chargeIds, allowOverpayment, token);

            foreach (var (chargeId, payAmount, overpaid) in plan.Payments)
            {
                await charges.RecordPaymentAsync(
                    chargeId,
                    payAmount,
                    plan.Transaction.BookingDate,
                    PaymentMethod.BankTransfer,
                    bankTransactionId: plan.Transaction.Id,
                    recordedByMemberId: confirmedByMemberId,
                    allowOverpayment: overpaid,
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

    public Task<ReconciliationBulkResult> ConfirmAllAsync(
        int bankAccountId,
        double minScore,
        int confirmedByMemberId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var today = await LocalTodayAsync(token);
            await recurring.EnsureChargesAsync(today, token);

            var candidates = await ReconciliationCandidates.LoadAsync(db, today, token);
            var transactions = await db.BankTransactions
                .Where(t => t.BankAccountId == bankAccountId
                    && t.Status == BankTransactionStatus.Unreviewed
                    && t.Amount > 0)
                .OrderBy(t => t.BookingDate)
                .ThenBy(t => t.Id)
                .ToListAsync(token);

            // Lo ya asignado en este lote, por deuda: las sugerencias se
            // calculan con lo pendiente que queda, no con la foto inicial
            // (si no, dos ingresos propondrían la misma deuda y el segundo
            // fallaría). Nunca se aceptan pagos de más en el lote.
            var assigned = new Dictionary<int, decimal>();
            var confirmed = 0;
            var skipped = 0;
            foreach (var transaction in transactions)
            {
                var effective = Discount(candidates, assigned);
                var top = matcher.Suggest(transaction, effective).Take(2).ToList();
                var best = top.FirstOrDefault();
                if (best is null
                    || best.Score < minScore
                    || best.FeeChargeIds.Count == 0
                    || !BulkConfirmationRules.IsDecisive(best, top.Skip(1).FirstOrDefault(), weights))
                {
                    skipped++;
                    continue;
                }

                // Con cuota mensual, el lote confirma el mes que propone
                // SuggestMonth (con el reparto entre meses si el importe da
                // para varios), no las deudas que traiga el emparejador.
                var chargeIds = best.FeeChargeIds;
                if (await TryMonthlyAllocationAsync(
                    best.MemberId, transaction.BookingDate, transaction.Amount, token) is { Count: > 0 } monthly)
                {
                    chargeIds = monthly;
                }

                ConfirmPlan plan;
                try
                {
                    plan = await PlanAsync(transaction.Id, best.MemberId, chargeIds, false, token);
                }
                catch (Exception ex) when (ex is ReconciliationException
                    || ex is FeeOverpaymentException
                    || ex is KeyNotFoundException
                    || ex is InvalidOperationException)
                {
                    skipped++;
                    continue;
                }

                foreach (var (chargeId, payAmount, overpaid) in plan.Payments)
                {
                    await charges.RecordPaymentAsync(
                        chargeId,
                        payAmount,
                        plan.Transaction.BookingDate,
                        PaymentMethod.BankTransfer,
                        bankTransactionId: plan.Transaction.Id,
                        recordedByMemberId: confirmedByMemberId,
                        allowOverpayment: overpaid,
                        ct: token);
                    assigned[chargeId] = assigned.GetValueOrDefault(chargeId) + payAmount;
                }

                plan.Transaction.Status = BankTransactionStatus.Matched;
                plan.Transaction.ReviewedByMemberId = confirmedByMemberId;
                plan.Transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;
                confirmed++;
            }

            await db.SaveChangesAsync(token);
            return new ReconciliationBulkResult(confirmed, skipped);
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
                ?? throw new ReconciliationException(
                    ReconciliationErrorCode.TransactionNotFound,
                    $"No existe el movimiento {transactionId}.");

            // Un movimiento clasificado no se puede devolver a Unreviewed
            // sin quitarle antes la categoria: quedaria sin revisar y con
            // categoria a la vez. Se quita primero desde Contabilidad.
            if (transaction.Status == BankTransactionStatus.Categorized)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.AlreadyCategorized,
                    $"El movimiento {transactionId} ya esta clasificado; quita la categoria antes de deshacerlo.");
            }

            // Los pagos se quitan directamente en el DbContext: es la única
            // vía legítima para pagos bancarios (solo para la conciliación).
            // IFeeChargeService.RemovePaymentAsync los rechaza para que no
            // se borren a mano desde la ficha de la deuda.
            var removed = await db.FeePayments
                .Include(p => p.FeeCharge)
                .Where(p => p.BankTransactionId == transactionId)
                .ToListAsync(token);
            var memberIds = removed
                .Select(p => p.FeeCharge!.MemberId)
                .Distinct()
                .ToList();
            db.FeePayments.RemoveRange(removed);

            transaction.Status = BankTransactionStatus.Unreviewed;
            transaction.ReviewedByMemberId = null;
            transaction.ReviewedAtUtc = null;
            await db.SaveChangesAsync(token);

            // Los recibos de las cuotas afectadas se anulan (si dejaron
            // de estar pagadas del todo) en esta misma transacción.
            foreach (var chargeId in removed.Select(p => p.FeeChargeId).Distinct())
            {
                await receipts.SyncAfterPaymentRemovedAsync(chargeId, token);
            }

            await ForgetUnusedAliasAsync(transaction, memberIds, token);
            return true;
        }, ct);

    // Con cuota mensual, propone el mes de SuggestMonth con su reparto;
    // sin cuota mensual (o si algo falla), devuelve null y se usan las
    // deudas del emparejador.
    private async Task<IReadOnlyList<int>?> TryMonthlyAllocationAsync(
        int memberId, DateOnly bookingDate, decimal amount, CancellationToken ct)
    {
        try
        {
            var suggested = await recurring.SuggestMonthAsync(memberId, bookingDate, amount, ct);
            return await recurring.OrderChargesForAmountAsync(memberId, suggested.PeriodStart, amount, ct);
        }
        catch (Exception ex) when (ex is KeyNotFoundException
            || ex is InvalidOperationException
            || ex is ArgumentException)
        {
            return null;
        }
    }
    // Comprueba todo antes de escribir nada: el movimiento está sin revisar
    // y es un ingreso, las deudas existen, son del socio, no están anuladas
    // y tienen pendiente. Reparte el importe en el orden dado (como mucho
    // lo pendiente de cada una); si sobra, con allowOverpayment se suma al
    // pago de la última deuda y sin él da FeeOverpaymentException.
    private async Task<ConfirmPlan> PlanAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        bool allowOverpayment,
        CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct)
            ?? throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotFound,
                $"No existe el movimiento {transactionId}.");

        if (transaction.Status != BankTransactionStatus.Unreviewed)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.TransactionAlreadyReviewed,
                $"El movimiento {transactionId} ya está revisado.");
        }

        if (transaction.Amount <= 0)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotIncome,
                $"El movimiento {transactionId} no es un ingreso y no se puede emparejar.");
        }

        _ = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct)
            ?? throw new ReconciliationException(
                ReconciliationErrorCode.MemberNotFound,
                $"No existe el socio {memberId}.");

        if (chargeIds.Count == 0)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.NoChargesGiven,
                "Hay que indicar al menos una deuda para asignar el ingreso.");
        }

        var today = await LocalTodayAsync(ct);
        var payments = new List<(int ChargeId, decimal Amount, bool Overpaid)>();
        var remaining = transaction.Amount;
        foreach (var chargeId in chargeIds)
        {
            var charge = await db.FeeCharges
                .Include(c => c.Payments)
                .FirstOrDefaultAsync(c => c.Id == chargeId, ct)
                ?? throw new ReconciliationException(
                    ReconciliationErrorCode.ChargeNotFound,
                    $"No existe la deuda {chargeId}.");

            if (charge.MemberId != memberId)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.ChargeOfAnotherMember,
                    $"La deuda {chargeId} no es del socio {memberId}.");
            }

            var state = FeeChargeStatusCalculator.Compute(charge, charge.Payments, today);
            if (charge.CancelledAtUtc is not null || state.Status == FeeChargeStatus.Cancelled)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.ChargeCancelled,
                    $"La deuda {chargeId} está anulada y no admite pagos.");
            }

            if (state.PendingAmount <= 0)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.ChargeAlreadyPaid,
                    $"La deuda {chargeId} ya está pagada.");
            }

            var pay = Math.Min(state.PendingAmount, remaining);
            if (pay <= 0)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.ChargesExceedAmount,
                    $"El importe del movimiento no da para la deuda {chargeId}: sobran deudas en la lista.");
            }

            payments.Add((chargeId, pay, false));
            remaining -= pay;
        }

        if (remaining > 0)
        {
            if (!allowOverpayment)
            {
                var covered = transaction.Amount - remaining;
                throw new FeeOverpaymentException(transaction.Amount, covered);
            }

            var last = payments[^1];
            payments[^1] = (last.ChargeId, last.Amount + remaining, true);
        }

        return new ConfirmPlan(transaction, payments);
    }

    private async Task<BankTransaction> LoadReviewableAsync(int transactionId, CancellationToken ct)
    {
        var transaction = await db.BankTransactions
            .FirstOrDefaultAsync(t => t.Id == transactionId, ct)
            ?? throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotFound,
                $"No existe el movimiento {transactionId}.");

        if (transaction.Status != BankTransactionStatus.Unreviewed)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.TransactionAlreadyReviewed,
                $"El movimiento {transactionId} ya está revisado.");
        }

        if (transaction.Amount <= 0)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotIncome,
                $"El movimiento {transactionId} no es un ingreso y no se puede emparejar.");
        }

        return transaction;
    }

    // Candidatos con lo ya asignado en este lote descontado de cada deuda
    // (las pagadas del todo desaparecen): las sugerencias del siguiente
    // movimiento no proponen lo que ya se ha repartido.
    private static List<PaymentCandidate> Discount(
        List<PaymentCandidate> candidates,
        Dictionary<int, decimal> assigned) =>
        candidates.Select(c => c with
        {
            PendingCharges = c.PendingCharges
                .Select(p => p with
                {
                    PendingAmount = p.PendingAmount - assigned.GetValueOrDefault(p.ChargeId),
                })
                .Where(p => p.PendingAmount > 0)
                .ToList(),
        }).ToList();

    // Tras deshacer, el alias que produjo este movimiento se olvida si
    // ningún otro movimiento Matched con pagos de deudas de ese socio lo
    // produce: si el tesorero lo asigna a otro socio, la próxima vez ya no
    // propone al anterior. Sin cambiar el esquema.
    private async Task ForgetUnusedAliasAsync(
        BankTransaction transaction,
        List<int> memberIds,
        CancellationToken ct)
    {
        var alias = PayerTextNormalizer.AliasText(transaction.Movement, transaction.Details);
        if (alias.Length == 0 || memberIds.Count == 0)
        {
            return;
        }

        foreach (var memberId in memberIds)
        {
            var others = await db.BankTransactions
                .AsNoTracking()
                .Where(t => t.Id != transaction.Id && t.Status == BankTransactionStatus.Matched)
                .Where(t => db.FeePayments.Any(p =>
                    p.BankTransactionId == t.Id && p.FeeCharge!.MemberId == memberId))
                .Select(t => new { t.Movement, t.Details })
                .ToListAsync(ct);
            var stillUsed = others.Any(t =>
                string.Equals(PayerTextNormalizer.AliasText(t.Movement, t.Details), alias, StringComparison.Ordinal));
            if (stillUsed)
            {
                continue;
            }

            var row = await db.MemberPayerAliases
                .FirstOrDefaultAsync(a => a.MemberId == memberId && a.Text == alias, ct);
            if (row is not null)
            {
                db.MemberPayerAliases.Remove(row);
            }
        }

        await db.SaveChangesAsync(ct);
    }
    // Guarda el texto del ordenante (sin tipos de movimiento ni conceptos)
    // como alias del socio, sin duplicados: la columna Text ya va en
    // minúsculas y el índice único es (MemberId, Text).
    private async Task LearnAliasAsync(int memberId, BankTransaction transaction, CancellationToken ct)
    {
        if (!PayerTextNormalizer.IsWorthLearning(transaction.Movement, transaction.Details))
        {
            return;
        }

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

    // La fecha de negocio va en la zona horaria de la asociación (la misma
    // fila que usa el resto de la app), sin escribirla: esta llamada puede
    // correr dentro de una transacción abierta. Los instantes de auditoría
    // siguen en UTC.
    private async Task<DateOnly> LocalTodayAsync(CancellationToken ct)
    {
        var timeZoneId = await db.AssociationSettings
            .AsNoTracking()
            .Where(s => s.Id == 1)
            .Select(s => s.TimeZoneId)
            .FirstOrDefaultAsync(ct) ?? "Europe/Madrid";
        var zone = AssociationTimeZone.Resolve(timeZoneId);
        var utc = DateTime.SpecifyKind(time.GetUtcNow().UtcDateTime, DateTimeKind.Utc);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone));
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

    private sealed record ConfirmPlan(BankTransaction Transaction, List<(int ChargeId, decimal Amount, bool Overpaid)> Payments);
}
