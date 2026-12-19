using System.Globalization;
using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Core.Ledger;

// Caso de uso de la caja de efectivo: apuntes y cobro de cuotas en efectivo.
// Cada escritura abre UNA transaccion con IUnitOfWork (o se une a la de
// quien llama), y el reparto de un cobro entre meses reutiliza
// IFeeChargeService: o se guarda el pago y su apunte, o no se guarda nada.
// Las lecturas se reenvían a ICashBookQueryService.
public sealed class CashBookService(
    ICashMovementRepository entries,
    ICashAccountRepository accounts,
    ILedgerCategoryRepository categories,
    IFeeChargeRepository feeCharges,
    IMemberRepository members,
    ICashBookQueryService queries,
    IUnitOfWork unitOfWork,
    IFeeChargeService charges,
    IRecurringFeeService recurring,
    TimeProvider time,
    IReceiptService receipts) : ICashBookService
{
    public const int MaxDescriptionLength = LedgerRules.CashEntryDescriptionMaxLength;

    public Task<CashEntry> AddEntryAsync(
        int cashAccountId,
        DateOnly date,
        string description,
        decimal amount,
        int? categoryId,
        int? createdByMemberId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var cleanDescription = LedgerRules.CleanEntryDescription(description);
            LedgerRules.ValidateEntryAmount(amount);

            var account = await FindActiveAccountAsync(cashAccountId, token);
            await ValidateCategoryAsync(categoryId, amount, token);

            var entry = new CashEntry
            {
                CashAccountId = account.Id,
                Date = date,
                Description = cleanDescription,
                Amount = amount,
                CategoryId = categoryId,
                CreatedAtUtc = time.GetUtcNow().UtcDateTime,
                CreatedByMemberId = createdByMemberId,
            };
            entries.Add(entry);
            await unitOfWork.SaveChangesAsync(token);
            return entry;
        }, ct);

    public Task<CashEntry> AddEntryAsync(
        CashEntryCreateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return AddEntryAsync(
            command.CashAccountId,
            command.Date,
            command.Description,
            command.Amount,
            command.CategoryId,
            command.CreatedByMemberId,
            ct);
    }

    public Task<CashEntry> UpdateEntryAsync(
        int entryId,
        DateOnly date,
        string description,
        decimal amount,
        int? categoryId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var cleanDescription = LedgerRules.CleanEntryDescription(description);
            LedgerRules.ValidateEntryAmount(amount);

            var entry = await entries.FindAsync(entryId, token)
                ?? throw new KeyNotFoundException($"No existe el apunte {entryId}.");

            if (entry.FeePaymentId.HasValue
                && (entry.Amount != amount || entry.Date != date))
            {
                throw new InvalidOperationException(
                    "El apunte de un cobro de cuota no se puede cambiar de importe ni de fecha.");
            }

            await ValidateCategoryAsync(categoryId, amount, token);

            entry.Date = date;
            entry.Description = cleanDescription;
            entry.Amount = amount;
            entry.CategoryId = categoryId;
            entry.UpdatedAtUtc = time.GetUtcNow().UtcDateTime;
            await unitOfWork.SaveChangesAsync(token);
            return entry;
        }, ct);

    public Task<CashEntry> UpdateEntryAsync(
        CashEntryUpdateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return UpdateEntryAsync(
            command.EntryId,
            command.Date,
            command.Description,
            command.Amount,
            command.CategoryId,
            ct);
    }

    public Task DeleteEntryAsync(int entryId, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var entry = await entries.FindAsync(entryId, token)
                ?? throw new KeyNotFoundException($"No existe el apunte {entryId}.");

            FeeCharge? charge = null;
            if (entry.FeePaymentId is { } paymentId)
            {
                charge = await feeCharges.FindByPaymentAsync(paymentId, token);
            }

            entries.Remove(entry);
            await unitOfWork.SaveChangesAsync(token);

            if (charge is not null
                && charge.RemoveCashPayment(entry.FeePaymentId!.Value) is { } payment)
            {
                // El pago solo lo usa este apunte: al borrarlo, el mes vuelve
                // a estar pendiente, y su recibo se anula en la misma
                // transacción si la cuota dejó de estar pagada del todo.
                feeCharges.RemovePayment(payment);
                await unitOfWork.SaveChangesAsync(token);
                await receipts.SyncAfterPaymentRemovedAsync(charge.Id, token);
            }

            return true;
        }, ct);

    public Task<IReadOnlyList<CashEntry>> RecordFeeCashPaymentAsync(
        int memberId,
        DateOnly month,
        decimal amount,
        DateOnly date,
        int cashAccountId,
        int reviewerId,
        CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            if (amount <= 0)
            {
                throw new ArgumentException("El importe tiene que ser mayor que cero.", nameof(amount));
            }

            if (MoneyRules.HasMoreThanTwoDecimals(amount))
            {
                throw new ArgumentException("El importe no puede tener más de 2 decimales.", nameof(amount));
            }

            var account = await FindActiveAccountAsync(cashAccountId, token);

            _ = await members.FindUntrackedAsync(memberId, token)
                ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

            // Mismo planificador que el banco: el mes elegido primero y
            // despues los pendientes de mas antiguo a mas nuevo, recortando
            // por lo que da el importe.
            var order = await recurring.OrderChargesForAmountAsync(
                memberId, month, amount, token);

            // Se cargan todas las deudas antes de registrar ningún pago, con
            // sus pagos (IFeeChargeRepository los incluye siempre).
            var chargeIds = order.Distinct().ToList();
            var byId = new Dictionary<int, FeeCharge>();
            foreach (var chargeId in chargeIds)
            {
                if (await feeCharges.FindAsync(chargeId, token) is { } found)
                {
                    byId[chargeId] = found;
                }
            }

            var culture = CultureInfo.CurrentCulture;
            var now = time.GetUtcNow().UtcDateTime;
            var remaining = amount;
            var created = new List<CashEntry>();
            int? lastChargeId = null;

            foreach (var chargeId in chargeIds)
            {
                if (!byId.TryGetValue(chargeId, out var charge) || remaining <= 0)
                {
                    continue;
                }

                var pending = charge.Amount - charge.Payments.Sum(p => p.Amount);
                var pay = Math.Min(pending, remaining);
                if (pay <= 0)
                {
                    continue;
                }

                var payment = await charges.RecordPaymentAsync(
                    charge.Id,
                    pay,
                    date,
                    PaymentMethod.Cash,
                    bankTransactionId: null,
                    recordedByMemberId: reviewerId,
                    ct: token);
                created.Add(BuildFeeEntry(payment, charge, account.Id, culture, now));
                remaining -= pay;
                lastChargeId = charge.Id;
            }

            if (remaining > 0)
            {
                // Sobra dinero: se cobra de mas en el ultimo mes, como el
                // flujo de pago de mas del banco con permiso.
                if (lastChargeId is null)
                {
                    throw new InvalidOperationException(
                        $"No se ha podido repartir el cobro del socio {memberId}.");
                }

                var charge = byId[lastChargeId.Value];
                var payment = await charges.RecordPaymentAsync(
                    charge.Id,
                    remaining,
                    date,
                    PaymentMethod.Cash,
                    bankTransactionId: null,
                    recordedByMemberId: reviewerId,
                    allowOverpayment: true,
                    ct: token);
                created.Add(BuildFeeEntry(payment, charge, account.Id, culture, now));
            }

            if (created.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No se ha podido repartir el cobro del socio {memberId}.");
            }

            entries.AddRange(created);
            await unitOfWork.SaveChangesAsync(token);
            return (IReadOnlyList<CashEntry>)created;
        }, ct);

    public Task<IReadOnlyList<CashEntry>> RecordFeeCashPaymentAsync(
        CashFeePaymentCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return RecordFeeCashPaymentAsync(
            command.MemberId,
            command.Month,
            command.Amount,
            command.Date,
            command.CashAccountId,
            command.ReviewerId,
            ct);
    }

    public Task<decimal> GetBalanceAsync(
        int cashAccountId, DateOnly date, CancellationToken ct = default) =>
        queries.GetBalanceAsync(cashAccountId, date, ct);

    public Task<decimal> GetTotalBalanceAsync(DateOnly date, CancellationToken ct = default) =>
        queries.GetTotalBalanceAsync(date, ct);

    public Task<IReadOnlyList<CashEntry>> GetEntriesAsync(
        int cashAccountId, CancellationToken ct = default) =>
        queries.GetEntriesAsync(cashAccountId, ct);

    private async Task<CashAccount> FindActiveAccountAsync(int cashAccountId, CancellationToken ct)
    {
        var account = await accounts.FindAsync(cashAccountId, ct)
            ?? throw new KeyNotFoundException($"No existe la caja {cashAccountId}.");
        if (!account.IsActive)
        {
            throw new InvalidOperationException($"La caja {cashAccountId} esta desactivada.");
        }

        return account;
    }

    private static CashEntry BuildFeeEntry(
        FeePayment payment,
        FeeCharge charge,
        int cashAccountId,
        CultureInfo culture,
        DateTime now)
    {
        // El mes del apunte es el del cargo (PeriodStart en las cuotas
        // mensuales; si no lo tiene, el vencimiento o la fecha del pago).
        var month = RecurringFeeCalendar.FirstOfMonth(
            charge.PeriodStart ?? (charge.DueDate != default ? charge.DueDate : payment.PaidOn));

        return new CashEntry
        {
            CashAccountId = cashAccountId,
            Date = payment.PaidOn,
            // Sin el nombre ni el alias del socio: la vista de Caja (y el
            // Estado de cuentas) los saca de la ficha enlazada por el pago.
            // Así, al anonimizar, desaparecen solos.
            Description = $"Cuota {RecurringFeeCalendar.FormatMonth(month, culture)}",
            Amount = payment.Amount,
            FeePaymentId = payment.Id,
            CreatedAtUtc = now,
            CreatedByMemberId = payment.RecordedByMemberId,
        };
    }

    private async Task ValidateCategoryAsync(
        int? categoryId, decimal amount, CancellationToken ct)
    {
        if (categoryId is null)
        {
            return;
        }

        var category = await categories.FindAsync(categoryId.Value, ct)
            ?? throw new KeyNotFoundException($"No existe la categoria {categoryId}.");

        if (!category.IsActive)
        {
            throw new InvalidOperationException($"La categoria {categoryId} esta desactivada.");
        }

        if (!LedgerRules.CategoryAccepts(category.Kind, amount))
        {
            throw new InvalidOperationException(
                $"La categoria {categoryId} no es del tipo del apunte.");
        }
    }

    private async Task<T> TransactAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var result = await work(ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
