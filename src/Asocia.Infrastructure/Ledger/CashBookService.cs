using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Ledger;

// Apuntes de la caja de efectivo y cobro de cuotas en efectivo. Cada
// escritura abre UNA transaccion (o reutiliza la de quien llama), y el
// reparto de un cobro entre meses reutiliza IFeeChargeService: o se guarda
// el pago y su apunte, o no se guarda nada.
public sealed class CashBookService(
    AsociaDbContext db,
    IFeeChargeService charges,
    IRecurringFeeService recurring,
    TimeProvider time,
    IReceiptService receipts) : ICashBookService
{
    public const int MaxDescriptionLength = 300;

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
            var cleanDescription = CleanDescription(description);
            ValidateAmount(amount);

            var account = await db.CashAccounts
                .FirstOrDefaultAsync(a => a.Id == cashAccountId, token)
                ?? throw new KeyNotFoundException($"No existe la caja {cashAccountId}.");
            if (!account.IsActive)
            {
                throw new InvalidOperationException($"La caja {cashAccountId} esta desactivada.");
            }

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
            db.CashEntries.Add(entry);
            await db.SaveChangesAsync(token);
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
            var cleanDescription = CleanDescription(description);
            ValidateAmount(amount);

            var entry = await db.CashEntries
                .FirstOrDefaultAsync(e => e.Id == entryId, token)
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
            await db.SaveChangesAsync(token);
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
            var entry = await db.CashEntries
                .FirstOrDefaultAsync(e => e.Id == entryId, token)
                ?? throw new KeyNotFoundException($"No existe el apunte {entryId}.");

            FeePayment? payment = null;
            if (entry.FeePaymentId is { } paymentId)
            {
                payment = await db.FeePayments
                    .FirstOrDefaultAsync(p => p.Id == paymentId, token);
            }

            db.CashEntries.Remove(entry);
            await db.SaveChangesAsync(token);

            if (payment is not null)
            {
                // El pago solo lo usa este apunte: al borrarlo, el mes vuelve
                // a estar pendiente, y su recibo se anula en la misma
                // transacción si la cuota dejó de estar pagada del todo.
                var chargeId = payment.FeeChargeId;
                db.FeePayments.Remove(payment);
                await db.SaveChangesAsync(token);
                await receipts.SyncAfterPaymentRemovedAsync(chargeId, token);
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

            var account = await db.CashAccounts
                .FirstOrDefaultAsync(a => a.Id == cashAccountId, token)
                ?? throw new KeyNotFoundException($"No existe la caja {cashAccountId}.");
            if (!account.IsActive)
            {
                throw new InvalidOperationException($"La caja {cashAccountId} esta desactivada.");
            }

            var member = await db.Members
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == memberId, token)
                ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

            // Mismo planificador que el banco: el mes elegido primero y
            // despues los pendientes de mas antiguo a mas nuevo, recortando
            // por lo que da el importe.
            var order = await recurring.OrderChargesForAmountAsync(
                memberId, month, amount, token);

            var chargeIds = order.Distinct().ToList();
            var loaded = await db.FeeCharges
                .Include(c => c.Payments)
                .Where(c => chargeIds.Contains(c.Id))
                .ToListAsync(token);
            var byId = loaded.ToDictionary(c => c.Id);

            var culture = CultureInfo.CurrentCulture;
            var now = time.GetUtcNow().UtcDateTime;
            var remaining = amount;
            var entries = new List<CashEntry>();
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
                entries.Add(BuildFeeEntry(payment, charge, account.Id, culture, now));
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
                entries.Add(BuildFeeEntry(payment, charge, account.Id, culture, now));
            }

            if (entries.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No se ha podido repartir el cobro del socio {memberId}.");
            }

            db.CashEntries.AddRange(entries);
            await db.SaveChangesAsync(token);
            return (IReadOnlyList<CashEntry>)entries;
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

    public async Task<decimal> GetBalanceAsync(
        int cashAccountId, DateOnly date, CancellationToken ct = default)
    {
        var account = await db.CashAccounts
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == cashAccountId, ct)
            ?? throw new KeyNotFoundException($"No existe la caja {cashAccountId}.");

        var entries = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccountId == cashAccountId && e.Date <= date)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0;

        return account.OpeningBalance + entries;
    }

    public async Task<decimal> GetTotalBalanceAsync(DateOnly date, CancellationToken ct = default)
    {
        var opening = await db.CashAccounts
            .AsNoTracking()
            .Where(a => a.IsActive)
            .SumAsync(a => (decimal?)a.OpeningBalance, ct) ?? 0;

        var entries = await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccount != null && e.CashAccount.IsActive && e.Date <= date)
            .SumAsync(e => (decimal?)e.Amount, ct) ?? 0;

        return opening + entries;
    }

    public async Task<IReadOnlyList<CashEntry>> GetEntriesAsync(
        int cashAccountId, CancellationToken ct = default) =>
        await db.CashEntries
            .AsNoTracking()
            .Where(e => e.CashAccountId == cashAccountId)
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Id)
            .ToListAsync(ct);

    private CashEntry BuildFeeEntry(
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

        var category = await db.LedgerCategories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == categoryId.Value, ct)
            ?? throw new KeyNotFoundException($"No existe la categoria {categoryId}.");

        if (!category.IsActive)
        {
            throw new InvalidOperationException($"La categoria {categoryId} esta desactivada.");
        }

        // Los traspasos valen para los dos signos; el resto, solo para el
        // suyo (gasto negative, ingreso positive).
        var expected = amount > 0 ? LedgerCategoryKind.Income : LedgerCategoryKind.Expense;
        if (category.Kind != expected && category.Kind != LedgerCategoryKind.Transfer)
        {
            throw new InvalidOperationException(
                $"La categoria {categoryId} no es del tipo del apunte.");
        }
    }

    private static string CleanDescription(string? description)
    {
        var clean = description?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new ArgumentException("La descripcion es obligatoria.", nameof(description));
        }

        if (clean.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"La descripcion no puede tener mas de {MaxDescriptionLength} caracteres.",
                nameof(description));
        }

        return clean;
    }

    private static void ValidateAmount(decimal amount)
    {
        if (amount == 0)
        {
            throw new ArgumentException("El importe no puede ser cero.", nameof(amount));
        }

        if (MoneyRules.HasMoreThanTwoDecimals(amount))
        {
            throw new ArgumentException("El importe no puede tener más de 2 decimales.", nameof(amount));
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
}
