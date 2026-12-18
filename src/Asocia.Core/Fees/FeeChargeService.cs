using Asocia.Core.Common;
using Asocia.Core.Members;

namespace Asocia.Core.Fees;

// Caso de uso de las deudas y sus pagos. Cada escritura comprueba las
// reglas dentro de una transacción de IUnitOfWork: si quien llama ya abrió
// una (Banking, Ledger), la nueva es «de paso» y confirma quien la abrió.
// Con SQLite y una sola instancia de la app, eso basta para que dos pagos
// simultáneos no dejen pagado de más sin permiso, y para que el recibo que
// emite un pago reciba el número siguiente sin huecos.
public sealed class FeeChargeService(
    IFeeChargeRepository charges,
    IFeeTypeRepository feeTypes,
    IMemberRepository members,
    ReceiptSynchronizer receipts,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IFeeChargeService
{
    public Task<FeeChargeGenerationResult> GenerateForPeriodAsync(
        int feeTypeId,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly dueDate,
        decimal amount,
        string concept,
        CancellationToken ct = default) =>
        TransactAsync(
            token => GenerateCoreAsync(feeTypeId, periodStart, periodEnd, dueDate, amount, concept, token),
            ct);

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
        TransactAsync(
            token => CreateCoreAsync(memberId, feeTypeId, amount, dueDate, concept, rejectPeriodicType: false, token),
            ct);

    public Task<FeeCharge> CreateAsync(
        FeeChargeCreateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return TransactAsync(
            token => CreateCoreAsync(
                command.MemberId,
                command.FeeTypeId,
                command.Amount,
                command.DueDate,
                command.Concept,
                rejectPeriodicType: true,
                token),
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
            async token =>
            {
                FeeRules.EnsureAmount(amount);
                var cleanNotes = FeeRules.CleanNotes(notes);
                var charge = await charges.FindAsync(chargeId, token)
                    ?? throw new KeyNotFoundException($"No existe la deuda {chargeId}.");

                var payment = charge.RecordPayment(
                    amount,
                    paidOn,
                    method,
                    bankTransactionId,
                    recordedByMemberId,
                    cleanNotes,
                    allowOverpayment,
                    time.GetUtcNow().UtcDateTime);
                await unitOfWork.SaveChangesAsync(token);

                // Si este pago completa la cuota, se emite su recibo en la
                // misma operación (banco, caja o a mano pasan por aquí).
                await receipts.SyncAfterPaymentRecordedAsync(charge.Id, token);
                return payment;
            },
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
        TransactAsync(
            async token =>
            {
                var charge = await charges.FindByPaymentAsync(paymentId, token)
                    ?? throw new KeyNotFoundException($"No existe el pago {paymentId}.");

                // Los pagos que llegaron por el banco no se borran sueltos (se
                // deshace la conciliación entera), y los cobros en efectivo se
                // borran desde la caja, apunte y pago a la vez.
                var payment = charge.RemovePayment(
                    paymentId, await charges.IsPaymentLinkedToCashEntryAsync(paymentId, token));
                charges.RemovePayment(payment);
                await unitOfWork.SaveChangesAsync(token);

                // Si la cuota dejó de estar pagada del todo, su recibo se
                // anula en esta misma transacción.
                await receipts.SyncAfterPaymentRemovedAsync(charge.Id, token);
                return true;
            },
            ct);

    public Task CancelAsync(int chargeId, string reason, CancellationToken ct = default) =>
        TransactAsync(
            async token =>
            {
                var cleanReason = FeeRules.CleanCancelReason(reason);
                var charge = await charges.FindAsync(chargeId, token)
                    ?? throw new KeyNotFoundException($"No existe la deuda {chargeId}.");

                // Una anulada no se vuelve a anular, y con pagos tampoco
                // (FeeRules.EnsureCanCancel). Sin pagos no hay recibo emitido
                // que anular.
                charge.Cancel(cleanReason, time.GetUtcNow().UtcDateTime);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            ct);

    public Task CancelAsync(
        FeeChargeCancelCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return CancelAsync(command.ChargeId, command.Reason, ct);
    }

    private async Task<FeeChargeGenerationResult> GenerateCoreAsync(
        int feeTypeId,
        DateOnly periodStart,
        DateOnly periodEnd,
        DateOnly dueDate,
        decimal amount,
        string concept,
        CancellationToken ct)
    {
        FeeRules.EnsureAmount(amount);

        if (periodEnd < periodStart)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeGenerateCommand.PeriodEnd), FeeRuleCode.PeriodEndBeforeStart)]);
        }

        var cleanConcept = FeeRules.CleanConcept(concept);
        var feeType = await feeTypes.FindAsync(feeTypeId, ct);

        // Solo un tipo periódico se genera por periodos: uno de ingreso o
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

        // Activo en periodStart: alta anterior o igual y baja posterior (o
        // sin baja). Las cuentas técnicas no son socios: no entran.
        var activeMemberIds = await members.ListRealMemberIdsActiveOnAsync(periodStart, ct);
        var existing = new HashSet<int>(await charges.ListMemberIdsWithChargeAsync(feeTypeId, periodStart, ct));

        var now = time.GetUtcNow().UtcDateTime;
        var created = 0;
        foreach (var memberId in activeMemberIds)
        {
            if (!existing.Add(memberId))
            {
                continue;
            }

            charges.Add(new FeeCharge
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

        await unitOfWork.SaveChangesAsync(ct);
        return new FeeChargeGenerationResult(created, activeMemberIds.Count - created);
    }

    private async Task<FeeCharge> CreateCoreAsync(
        int memberId,
        int feeTypeId,
        decimal amount,
        DateOnly dueDate,
        string concept,
        bool rejectPeriodicType,
        CancellationToken ct)
    {
        FeeRules.EnsureAmount(amount);
        var cleanConcept = FeeRules.CleanConcept(concept);

        var member = await members.FindAsync(memberId, ct)
            ?? throw new FeeValidationException(
                [new(nameof(FeeChargeCreateCommand.MemberId), FeeRuleCode.MemberNotFound)]);
        if (member.IsSystemAccount)
        {
            throw new FeeValidationException(
                [new(nameof(FeeChargeCreateCommand.MemberId), FeeRuleCode.MemberSystemAccount)]);
        }

        var feeType = await feeTypes.FindAsync(feeTypeId, ct);

        // Una cuota suelta es de ingreso o extraordinaria: las periódicas se
        // generan por periodos con GenerateForPeriodAsync. La firma clásica
        // lo permite (la usan otros módulos y tests para sembrar datos); el
        // comando del formulario sí lo rechaza.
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
        charges.Add(charge);
        await unitOfWork.SaveChangesAsync(ct);
        return charge;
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
}
