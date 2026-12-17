using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// Deudas y pagos de cuotas. Cada escritura comprueba las reglas dentro de
// una transaccion: si quien llama ya abrio una (tarea 032), se reutiliza
// y no se abre otra. Con SQLite y una sola instancia de la app, eso basta
// para que dos pagos simultaneos no dejen pagado de mas sin permiso.
public sealed class FeeChargeService(AsociaDbContext db, TimeProvider time) : IFeeChargeService
{
    public Task<FeeChargeGenerationResult> GenerateForPeriodAsync(
        int feeTypeId,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly dueDate,
        decimal amount,
        string concept,
        CancellationToken ct = default) =>
        GenerateCoreAsync(feeTypeId, periodStart, periodEnd, dueDate, amount, concept, ct);

    public Task<FeeChargeGenerationResult> GenerateAsync(
        FeeChargeGenerateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return GenerateForPeriodAsync(
            command.FeeTypeId,
            command.PeriodStart,
            command.PeriodEnd,
            command.DueDate,
            command.Amount,
            command.Concept,
            ct);
    }

    public Task<FeeCharge> CreateSingleAsync(
        int memberId,
        int feeTypeId,
        decimal amount,
        DateOnly dueDate,
        string concept,
        CancellationToken ct = default) =>
        CreateCoreAsync(memberId, feeTypeId, amount, dueDate, concept, rejectPeriodicType: false, ct);

    public Task<FeeCharge> CreateAsync(
        FeeChargeCreateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CreateCoreAsync(
            command.MemberId,
            command.FeeTypeId,
            command.Amount,
            command.DueDate,
            command.Concept,
            rejectPeriodicType: true,
            ct);
    }

    public Task<FeePayment> RecordPaymentAsync(
        int chargeId,
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method,
        int? bankTransactionId = null,
        int? recordedByMemberId = null,
        string? notes = null,
        bool allowOverpayment = false,
        CancellationToken ct = default) =>
        TransactAsync(
            token => RecordPaymentCoreAsync(
                chargeId,
                amount,
                paidOn,
                method,
                bankTransactionId,
                recordedByMemberId,
                notes,
                allowOverpayment,
                token),
            ct);

    public Task<FeePayment> RecordPaymentAsync(
        FeePaymentCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return RecordPaymentAsync(
            command.ChargeId,
            command.Amount,
            command.PaidOn,
            command.Method,
            bankTransactionId: null,
            recordedByMemberId: command.RecordedByMemberId,
            notes: command.Notes,
            allowOverpayment: command.AllowOverpayment,
            ct);
    }

    public Task RemovePaymentAsync(int paymentId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var payment = await db.FeePayments.FirstOrDefaultAsync(p => p.Id == paymentId, token)
                ?? throw new KeyNotFoundException($"No existe el pago {paymentId}.");

            // Los pagos que llegaron por el banco no se borran sueltos: la
            // única vía es deshacer la conciliación entera (UndoAsync en la
            // tarea 032), que quita todos los pagos del movimiento.
            if (payment.BankTransactionId.HasValue)
            {
                throw new BankPaymentRemovalException(payment.Id, payment.BankTransactionId.Value);
            }

            // Los cobros en efectivo tienen su apunte de caja enlazado: se
            // borran desde la caja (apunte y pago a la vez).
            if (await db.CashEntries.AnyAsync(e => e.FeePaymentId == payment.Id, token))
            {
                throw new CashPaymentRemovalException(payment.Id);
            }

            var chargeId = payment.FeeChargeId;
            db.FeePayments.Remove(payment);
            await db.SaveChangesAsync(token);

            // Si la cuota dejó de estar pagada del todo, su recibo se
            // anula en esta misma transacción.
            await ReceiptSynchronizer.SyncAfterPaymentRemovedAsync(db, time, chargeId, token);
            return true;
        }, ct);

    public Task CancelAsync(int chargeId, string reason, CancellationToken ct = default) =>
        TransactAsync(
            async token =>
            {
                var cleanReason = CleanReason(reason);
                var charge = await db.FeeCharges.FirstOrDefaultAsync(c => c.Id == chargeId, token)
                    ?? throw new KeyNotFoundException($"No existe la deuda {chargeId}.");

                if (charge.CancelledAtUtc is not null)
                {
                    throw new InvalidOperationException($"La deuda {chargeId} ya está anulada.");
                }

                // Con dinero encima no se anula: el pago quedaría colgado de
                // una cuota anulada y el movimiento del banco seguiría
                // conciliado. Primero se quita el pago por su vía (a mano,
                // desde la caja o deshaciendo la conciliación).
                if (await db.FeePayments.AnyAsync(p => p.FeeChargeId == chargeId, token))
                {
                    throw new FeeValidationException(
                        [new(nameof(FeeChargeCancelCommand.ChargeId), FeeRuleCode.ChargeHasPayments)]);
                }

                // Sin pagos no hay recibo emitido que anular.
                charge.CancelledAtUtc = time.GetUtcNow().UtcDateTime;
                charge.CancelReason = cleanReason;
                await db.SaveChangesAsync(token);
                return true;
            },
            ct);

    public Task CancelAsync(
        FeeChargeCancelCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CancelAsync(command.ChargeId, command.Reason, ct);
    }

    private Task<FeeChargeGenerationResult> GenerateCoreAsync(
        int feeTypeId,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly dueDate,
        decimal amount,
        string concept,
        CancellationToken ct) =>
        TransactAsync(async token =>
        {
            EnsureAmount(amount);

            if (periodEnd < periodStart)
            {
                throw new FeeValidationException(
                    [new(nameof(FeeChargeGenerateCommand.PeriodEnd), FeeRuleCode.PeriodEndBeforeStart)]);
            }

            var cleanConcept = CleanConcept(concept);
            var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, token);

            // Solo un tipo periodico se genera por periodos: uno de ingreso o
            // extraordinario se crea suelto, socio a socio.
            if (feeType is not null && feeType.Kind != FeeKind.Periodic)
            {
                throw new FeeValidationException(
                    [new(nameof(FeeChargeGenerateCommand.FeeTypeId), FeeRuleCode.FeeTypeMustBePeriodic)]);
            }

            if (feeType is null)
            {
                throw new FeeValidationException(
                    [new(nameof(FeeChargeGenerateCommand.FeeTypeId), FeeRuleCode.FeeTypeNotFound)]);
            }

            // Activo en periodStart: alta anterior o igual y baja posterior (o sin baja).
            // Las cuentas técnicas no son socios: no entran en las cuotas.
            var activeMemberIds = await db.Members
                .OnlyRealMembers()
                .Where(m => m.JoinedOn <= periodStart && (m.LeftOn == null || m.LeftOn > periodStart))
                .Select(m => m.Id)
                .ToListAsync(token);

            var existingMemberIds = await db.FeeCharges
                .Where(c => c.FeeTypeId == feeTypeId && c.PeriodStart == periodStart)
                .Select(c => c.MemberId)
                .ToListAsync(token);
            var existing = new HashSet<int>(existingMemberIds);

            var now = time.GetUtcNow().UtcDateTime;
            var created = 0;
            foreach (var memberId in activeMemberIds)
            {
                if (!existing.Add(memberId))
                {
                    continue;
                }

                db.FeeCharges.Add(new FeeCharge
                {
                    MemberId = memberId,
                    FeeTypeId = feeType.Id,
                    Concept = cleanConcept,
                    PeriodStart = periodStart,
                    PeriodEnd = periodEnd,
                    Amount = amount,
                    DueDate = dueDate,
                    CreatedAtUtc = now,
                });
                created++;
            }

            await db.SaveChangesAsync(token);
            return new FeeChargeGenerationResult(created, activeMemberIds.Count - created);
        }, ct);

    private Task<FeeCharge> CreateCoreAsync(
        int memberId,
        int feeTypeId,
        decimal amount,
        DateOnly dueDate,
        string concept,
        bool rejectPeriodicType,
        CancellationToken ct) =>
        TransactAsync(async token =>
        {
            EnsureAmount(amount);
            var cleanConcept = CleanConcept(concept);

            var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, token)
                ?? throw new FeeValidationException(
                    [new(nameof(FeeChargeCreateCommand.MemberId), FeeRuleCode.MemberNotFound)]);
            if (member.IsSystemAccount)
            {
                throw new FeeValidationException(
                    [new(nameof(FeeChargeCreateCommand.MemberId), FeeRuleCode.MemberSystemAccount)]);
            }

            var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, token);

            // Una cuota suelta es de ingreso o extraordinaria: las periodicas
            // se generan por periodos con GenerateForPeriodAsync. La firma
            // clasica lo permite (la usan otros modulos y tests para sembrar
            // datos); el comando del formulario si lo rechaza.
            if (rejectPeriodicType && feeType is not null && feeType.Kind == FeeKind.Periodic)
            {
                throw new FeeValidationException(
                    [new(nameof(FeeChargeCreateCommand.FeeTypeId), FeeRuleCode.FeeTypeMustNotBePeriodic)]);
            }

            if (feeType is null)
            {
                throw new FeeValidationException(
                    [new(nameof(FeeChargeCreateCommand.FeeTypeId), FeeRuleCode.FeeTypeNotFound)]);
            }

            var charge = new FeeCharge
            {
                MemberId = memberId,
                FeeTypeId = feeType.Id,
                Concept = cleanConcept,
                PeriodStart = null,
                PeriodEnd = null,
                Amount = amount,
                DueDate = dueDate,
                CreatedAtUtc = time.GetUtcNow().UtcDateTime,
            };
            db.FeeCharges.Add(charge);
            await db.SaveChangesAsync(token);
            return charge;
        }, ct);

    private Task<FeePayment> RecordPaymentCoreAsync(
        int chargeId,
        decimal amount,
        DateOnly paidOn,
        PaymentMethod method,
        int? bankTransactionId,
        int? recordedByMemberId,
        string? notes,
        bool allowOverpayment,
        CancellationToken ct) =>
        TransactAsync(async token =>
        {
            EnsureAmount(amount);
            var cleanNotes = CleanNotes(notes);
            var charge = await db.FeeCharges.FirstOrDefaultAsync(c => c.Id == chargeId, token)
                ?? throw new KeyNotFoundException($"No existe la deuda {chargeId}.");

            if (charge.CancelledAtUtc is not null)
            {
                throw new InvalidOperationException($"La deuda {chargeId} está anulada y no admite pagos.");
            }

            var paid = await db.FeePayments
                .Where(p => p.FeeChargeId == chargeId)
                .SumAsync(p => (decimal?)p.Amount, token) ?? 0;
            var pending = charge.Amount - paid;

            if (!allowOverpayment && amount > pending)
            {
                throw new FeeOverpaymentException(amount, pending);
            }

            var payment = new FeePayment
            {
                FeeChargeId = charge.Id,
                Amount = amount,
                PaidOn = paidOn,
                Method = method,
                BankTransactionId = bankTransactionId,
                RecordedByMemberId = recordedByMemberId,
                RecordedAtUtc = time.GetUtcNow().UtcDateTime,
                Notes = cleanNotes,
            };
            db.FeePayments.Add(payment);
            await db.SaveChangesAsync(token);

            // Si este pago completa la cuota, se emite su recibo en la
            // misma operación (banco, caja o a mano pasan por aquí).
            await ReceiptSynchronizer.SyncAfterPaymentRecordedAsync(db, time, charge.Id, token);
            return payment;
        }, ct);

    // Si ya hay una transaccion activa (la abrio quien llama), se trabaja
    // dentro de ella sin abrir otra ni confirmar: confirma quien la abrio.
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

    // Importe positivo y con dos decimales como mucho. Sigue siendo
    // ArgumentException a proposito: es la regla de dinero compartida con la
    // caja y el banco, y hay tests de otros modulos que fijan ese tipo.
    private static void EnsureAmount(decimal amount)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("El importe tiene que ser mayor que cero.", nameof(amount));
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            throw new ArgumentException("El importe no puede tener más de 2 decimales.", nameof(amount));
        }
    }

    private static string CleanConcept(string? concept)
    {
        var clean = concept?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCreateCommand.Concept), FeeRuleCode.ConceptRequired)]);
        }

        if (clean.Length > 200)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCreateCommand.Concept), FeeRuleCode.ConceptTooLong)]);
        }

        return clean;
    }

    private static string CleanReason(string? reason)
    {
        var clean = reason?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCancelCommand.Reason), FeeRuleCode.ReasonRequired)]);
        }

        if (clean.Length > 500)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCancelCommand.Reason), FeeRuleCode.ReasonTooLong)]);
        }

        return clean;
    }

    private static string? CleanNotes(string? notes)
    {
        var clean = notes?.Trim() ?? "";
        if (clean.Length == 0)
        {
            return null;
        }

        if (clean.Length > 500)
        {
            throw new FeeValidationException(
                [new(nameof(FeePaymentCommand.Notes), FeeRuleCode.NotesTooLong)]);
        }

        return clean;
    }
}
