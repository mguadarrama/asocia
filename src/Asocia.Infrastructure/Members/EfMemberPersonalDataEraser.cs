using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// IMemberPersonalDataEraser sobre el AsociaDbContext del scope: las copias
// de los datos personales de un exsocio en otros módulos. La decisión (quién
// se puede anonimizar y qué queda en la ficha) es de
// MemberAnonymizationService, en Core.
public sealed class EfMemberPersonalDataEraser(AsociaDbContext db) : IMemberPersonalDataEraser
{
    public async Task EraseAsync(MemberErasure erasure, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(erasure);
        var memberId = erasure.MemberId;
        var oldEmail = erasure.OldEmail;

        // Hijos del socio: alias de pagador y roles. Se leen antes de
        // borrarlos porque sus textos también pueden estar en las reglas.
        var payerAliases = await db.MemberPayerAliases
            .AsNoTracking()
            .Where(a => a.MemberId == memberId)
            .Select(a => a.Text)
            .ToListAsync(ct);
        await db.MemberPayerAliases
            .Where(a => a.MemberId == memberId)
            .ExecuteDeleteAsync(ct);
        await db.MemberRoles
            .Where(r => r.MemberId == memberId)
            .ExecuteDeleteAsync(ct);

        // Todos los emails del socio: los pendientes y fallidos, y también
        // los ya enviados. La cola no es un libro contable; conservar una
        // fila con la dirección del exsocio sería dejar un dato personal en
        // la base de datos. Se busca por el vínculo con la ficha (sobrevive a
        // un cambio de email) y, por si la fila es anterior a ese vínculo,
        // también por la dirección actual.
        await db.OutboxMessages
            .Where(o => o.MemberId == memberId
                || (oldEmail != null && o.ToAddress == oldEmail))
            .ExecuteDeleteAsync(ct);

        // Reglas de clasificación aprendidas con su nombre o su alias como
        // clave: el texto del banco las dejó ahí. Las reglas de gastos que no
        // son de una persona (una compañía, un concepto) no se tocan.
        var nameKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in payerAliases.Append(erasure.OldFullName).Append(erasure.OldAlias))
        {
            var key = TransactionFingerprint.Normalize(value);
            if (key.Length > 0)
            {
                nameKeys.Add(key);
            }
        }

        if (nameKeys.Count > 0)
        {
            var keys = nameKeys.ToList();
            await db.CategoryRules
                .Where(r => keys.Contains(r.MovementKey)
                    || (r.DetailsKey != null && keys.Contains(r.DetailsKey)))
                .ExecuteDeleteAsync(ct);
        }

        // Notas libres de los pagos del socio: las escribe quien cobra y
        // pueden llevar su nombre («pagado por…»). El pago y su importe se
        // conservan; la nota no es contabilidad.
        var memberChargeIds = db.FeeCharges
            .Where(c => c.MemberId == memberId)
            .Select(c => c.Id);
        await db.FeePayments
            .Where(p => memberChargeIds.Contains(p.FeeChargeId))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Notes, (string?)null), ct);

        // Recibos del socio (emitidos y anulados): la copia del nombre y
        // el NIF es un dato personal guardado por la aplicación, así que
        // se limpia igual que los demás. El nombre pasa a «Exsocio nº X»,
        // como en la ficha; el resto de la copia se conserva. Esta es la
        // única excepción a que la copia de un recibo no cambia nunca.
        var anonymizedReceiptName =
            $"{MemberAnonymization.AnonymizedFirstName} {MemberAnonymization.AnonymizedLastName(erasure.MemberNumber)}";
        await db.Receipts
            .Where(r => r.MemberId == memberId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.MemberName, anonymizedReceiptName)
                .SetProperty(r => r.MemberNationalId, (string?)null)
                .SetProperty(r => r.CancelReason, (string?)null), ct);

        // Apuntes de caja: la descripción de los cobros de cuota ya no copia
        // el nombre (la vista lo saca de la ficha enlazada), pero los que se
        // guardaron antes pueden llevarlo. Se reescriben sin datos
        // personales; el mes se conserva.
        var linkedCashEntries = await db.CashEntries
            .Include(e => e.FeePayment!).ThenInclude(p => p.FeeCharge)
            .Where(e => e.FeePayment != null
                && e.FeePayment.FeeCharge != null
                && e.FeePayment.FeeCharge.MemberId == memberId)
            .ToListAsync(ct);
        var culture = CultureInfo.CurrentCulture;
        foreach (var entry in linkedCashEntries)
        {
            var charge = entry.FeePayment!.FeeCharge!;
            var month = RecurringFeeCalendar.FirstOfMonth(
                charge.PeriodStart
                ?? (charge.DueDate != default ? charge.DueDate : entry.FeePayment.PaidOn));
            entry.Description = $"Cuota {RecurringFeeCalendar.FormatMonth(month, culture)}";
            entry.UpdatedAtUtc = erasure.NowUtc;
        }

        // Enlaces mágicos todavía utilizables. Los usados solo contienen el
        // hash y no permiten entrar.
        await db.MagicLinkTokens
            .Where(t => t.MemberId == memberId && t.UsedAtUtc == null)
            .ExecuteDeleteAsync(ct);

        // Historial: los detalles son nombres de campos, pero el historial
        // anterior puede delatar la actividad del socio. Se sustituye por
        // una única entrada.
        await db.MemberHistoryEntries
            .Where(h => h.MemberId == memberId)
            .ExecuteDeleteAsync(ct);

        // El historial de otros socios guardaba el nombre del administrador
        // que anonimizó. Ahora solo guarda su id (ByMemberId) y la vista
        // saca el nombre de la ficha; las filas antiguas se limpian.
        await db.MemberHistoryEntries
            .Where(h => h.ByMemberId == memberId
                && (h.Kind == MemberHistoryKind.Anonymized
                    || h.Kind == MemberHistoryKind.AnonymizedAtRequest))
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.Details, (string?)null), ct);
    }
}
