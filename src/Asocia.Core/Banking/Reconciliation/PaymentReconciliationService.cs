using Asocia.Core.Banking.Matching;
using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;

namespace Asocia.Core.Banking.Reconciliation;

// Confirma sugerencias, marca no-cuotas e ignorados, y deshace. Cada
// operación abre UNA transacción de IUnitOfWork que envuelve todos los
// pagos y el cambio de estado del movimiento: o se aplica todo o nada. Si
// quien llama ya abrió una, la nueva es «de paso» y confirma quien la abrió
// (igual que IFeeChargeService).
public sealed class PaymentReconciliationService(
    IBankMovementRepository movements,
    IMemberRepository members,
    IFeeChargeRepository feeCharges,
    IPaymentCandidateQueryService candidateQueries,
    IFeeChargeService charges,
    IPaymentMatcher matcher,
    MatchingWeights weights,
    IRecurringFeeService recurring,
    IReceiptService receipts,
    IUnitOfWork unitOfWork,
    IAssociationClock clock,
    TimeProvider time) : IPaymentReconciliationService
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

            MarkReviewed(plan.Transaction, BankTransactionStatus.Matched, confirmedByMemberId);
            await unitOfWork.SaveChangesAsync(token);

            if (learnAlias)
            {
                await LearnAliasAsync(memberId, plan.Transaction, token);
            }

            return true;
        }, ct);

    public async Task<ReconciliationBulkResult> ConfirmAllAsync(
        int bankAccountId,
        double minScore,
        int confirmedByMemberId,
        CancellationToken ct = default)
    {
        // El «hoy» de la asociación se pide antes de abrir la transacción
        // (IAssociationClock puede abrir su propio contexto).
        var today = await clock.TodayAsync(ct);

        return await TransactAsync(async token =>
        {
            await recurring.EnsureChargesAsync(today, token);

            var candidates = (await candidateQueries.LoadAsync(today, token)).ToList();
            var transactions = await movements.ListUnreviewedIncomesAsync(bankAccountId, token);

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

                MarkReviewed(plan.Transaction, BankTransactionStatus.Matched, confirmedByMemberId);
                confirmed++;
            }

            await unitOfWork.SaveChangesAsync(token);
            return new ReconciliationBulkResult(confirmed, skipped);
        }, ct);
    }

    public Task MarkNotAFeeAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await LoadReviewableAsync(transactionId, token);
            MarkReviewed(transaction, BankTransactionStatus.NotAFee, reviewedByMemberId);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task IgnoreAsync(int transactionId, int reviewedByMemberId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await LoadReviewableAsync(transactionId, token);
            MarkReviewed(transaction, BankTransactionStatus.Ignored, reviewedByMemberId);
            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task UndoAsync(int transactionId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var transaction = await movements.FindAsync(transactionId, token)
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

            // Los pagos del banco solo se quitan por aquí, con
            // FeeCharge.RemoveBankPayment: IFeeChargeService.RemovePaymentAsync
            // los rechaza para que no se borren a mano desde la ficha de la
            // deuda.
            var affected = await feeCharges.ListByBankTransactionAsync(transactionId, token);
            foreach (var charge in affected)
            {
                var paymentIds = charge.Payments
                    .Where(p => p.BankTransactionId == transactionId)
                    .Select(p => p.Id)
                    .OrderBy(id => id)
                    .ToList();
                foreach (var paymentId in paymentIds)
                {
                    if (charge.RemoveBankPayment(paymentId) is { } payment)
                    {
                        feeCharges.RemovePayment(payment);
                    }
                }
            }

            var memberIds = affected
                .Select(c => c.MemberId)
                .Distinct()
                .ToList();

            transaction.Status = BankTransactionStatus.Unreviewed;
            transaction.ReviewedByMemberId = null;
            transaction.ReviewedAtUtc = null;
            await unitOfWork.SaveChangesAsync(token);

            // Los recibos de las cuotas afectadas se anulan (si dejaron
            // de estar pagadas del todo) en esta misma transacción.
            foreach (var charge in affected)
            {
                await receipts.SyncAfterPaymentRemovedAsync(charge.Id, token);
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
    // pago de la última deuda y sin él da FeeOverpaymentException. Las
    // deudas se cargan de una vez (IFeeChargeRepository.ListByIdsAsync).
    private async Task<ConfirmPlan> PlanAsync(
        int transactionId,
        int memberId,
        IReadOnlyList<int> chargeIds,
        bool allowOverpayment,
        CancellationToken ct)
    {
        var transaction = await LoadReviewableAsync(transactionId, ct);

        _ = await members.FindAsync(memberId, ct)
            ?? throw new ReconciliationException(
                ReconciliationErrorCode.MemberNotFound,
                $"No existe el socio {memberId}.");

        if (chargeIds.Count == 0)
        {
            throw new ReconciliationException(
                ReconciliationErrorCode.NoChargesGiven,
                "Hay que indicar al menos una deuda para asignar el ingreso.");
        }

        var loaded = (await feeCharges.ListByIdsAsync(chargeIds, ct)).ToDictionary(c => c.Id);
        var payments = new List<(int ChargeId, decimal Amount, bool Overpaid)>();
        var remaining = transaction.Amount;
        foreach (var chargeId in chargeIds)
        {
            if (!loaded.TryGetValue(chargeId, out var charge))
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.ChargeNotFound,
                    $"No existe la deuda {chargeId}.");
            }

            if (charge.MemberId != memberId)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.ChargeOfAnotherMember,
                    $"La deuda {chargeId} no es del socio {memberId}.");
            }

            // La fecha solo decide IsOverdue, que aquí no se mira: el estado
            // anulado y lo pendiente no dependen de «hoy».
            var state = FeeChargeStatusCalculator.Compute(charge, charge.Payments, DateOnly.MinValue);
            if (state.Status == FeeChargeStatus.Cancelled)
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
        var transaction = await movements.FindAsync(transactionId, ct)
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

    // Estado de revisión con revisor y fecha. Los instantes de auditoría van
    // en UTC.
    private void MarkReviewed(BankTransaction transaction, BankTransactionStatus status, int reviewedByMemberId)
    {
        transaction.Status = status;
        transaction.ReviewedByMemberId = reviewedByMemberId;
        transaction.ReviewedAtUtc = time.GetUtcNow().UtcDateTime;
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
            var others = await movements.ListMatchedTextsForMemberAsync(memberId, transaction.Id, ct);
            var stillUsed = others.Any(t =>
                string.Equals(PayerTextNormalizer.AliasText(t.Movement, t.Details), alias, StringComparison.Ordinal));
            if (stillUsed)
            {
                continue;
            }

            if (await members.FindPayerAliasAsync(memberId, alias, ct) is { } row)
            {
                members.RemovePayerAlias(row);
            }
        }

        await unitOfWork.SaveChangesAsync(ct);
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

        if (!await members.PayerAliasExistsAsync(memberId, alias, ct))
        {
            members.AddPayerAlias(new MemberPayerAlias { MemberId = memberId, Text = alias });
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    // Abre la transacción (o la «de paso», si ya hay una) y confirma al
    // terminar. Sin confirmar, una excepción la deshace.
    private async Task<T> TransactAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var result = await work(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private sealed record ConfirmPlan(BankTransaction Transaction, List<(int ChargeId, decimal Amount, bool Overpaid)> Payments);
}
