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

            if (periodEnd < periodStart)
            {
                throw new ArgumentException("El fin del periodo no puede ser anterior a su inicio.", nameof(periodEnd));
            }

            var cleanConcept = CleanConcept(concept);
            var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, token)
                ?? throw new KeyNotFoundException($"No existe el tipo de cuota {feeTypeId}.");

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

    public Task<FeeCharge> CreateSingleAsync(
        int memberId,
        int feeTypeId,
        decimal amount,
        DateOnly dueDate,
        string concept,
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

            var cleanConcept = CleanConcept(concept);
            var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, token)
                ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");
            if (member.IsSystemAccount)
            {
                throw new InvalidOperationException(
                    $"La cuenta técnica {memberId} no puede tener cuotas.");
            }

            var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, token)
                ?? throw new KeyNotFoundException($"No existe el tipo de cuota {feeTypeId}.");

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
            return payment;
        }, ct);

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

            db.FeePayments.Remove(payment);
            await db.SaveChangesAsync(token);
            return true;
        }, ct);

    public Task CancelAsync(int chargeId, string reason, CancellationToken ct = default) =>
        TransactAsync(async token =>
        {
            var cleanReason = CleanReason(reason);
            var charge = await db.FeeCharges.FirstOrDefaultAsync(c => c.Id == chargeId, token)
                ?? throw new KeyNotFoundException($"No existe la deuda {chargeId}.");

            if (charge.CancelledAtUtc is not null)
            {
                throw new InvalidOperationException($"La deuda {chargeId} ya está anulada.");
            }

            charge.CancelledAtUtc = time.GetUtcNow().UtcDateTime;
            charge.CancelReason = cleanReason;
            await db.SaveChangesAsync(token);
            return true;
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

    private static string CleanConcept(string? concept)
    {
        var clean = concept?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new ArgumentException("El concepto es obligatorio.", nameof(concept));
        }

        if (clean.Length > 200)
        {
            throw new ArgumentException("El concepto no puede tener más de 200 caracteres.", nameof(concept));
        }

        return clean;
    }

    private static string CleanReason(string? reason)
    {
        var clean = reason?.Trim() ?? "";
        if (clean.Length == 0)
        {
            throw new ArgumentException("El motivo es obligatorio.", nameof(reason));
        }

        if (clean.Length > 500)
        {
            throw new ArgumentException("El motivo no puede tener más de 500 caracteres.", nameof(reason));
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
            throw new ArgumentException("Las notas no pueden tener más de 500 caracteres.", nameof(notes));
        }

        return clean;
    }
}
