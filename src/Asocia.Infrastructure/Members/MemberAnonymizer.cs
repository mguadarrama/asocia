using System.Globalization;
using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Borra los datos personales de un exsocio conservando la contabilidad.
//
// Qué NO toca: cuotas (FeeCharge), pagos (FeePayment), movimientos del
// banco (BankTransaction) ni el importe de los apuntes de caja (CashEntry).
// La ley obliga a conservar la contabilidad unos años y queda asociada a
// «Exsocio nº X». Tampoco reescribe el texto original del banco
// (Movement/Details): es el justificante que devolvió la entidad y puede
// contener el nombre del ordenante. Se documenta aquí para que quede claro
// en la revisión de privacidad.
//
// Sí limpia las copias que la propia aplicación hizo de esos datos: la
// descripción de los apuntes de caja, la cola de emails, las reglas de
// clasificación aprendidas, el historial de otros socios y la copia del
// socio que guardan los recibos (nombre y NIF; el motivo de anulación
// también, porque es texto libre escrito por una persona). Los recibos
// son la única excepción a «la copia de datos del recibo no cambia»: se
// conserva todo lo demás (número, importe, periodo, fechas, forma de
// pago, estado y datos de la entidad).
public sealed class MemberAnonymizer(
    AsociaDbContext db,
    IAssociationSettingsProvider settings,
    TimeProvider time) : IMemberAnonymizer
{
    // Valores visibles del registro anonimizado. No son textos de interfaz:
    // son los datos que quedan en la ficha y en la contabilidad.
    public const string AnonymizedFirstName = "Exsocio";

    // Un socio anonimizado siempre conserva su número; el caso sin número
    // (cuenta técnica) no llega aquí, pero el texto no puede romperse.
    public static string AnonymizedLastName(int? memberNumber) =>
        memberNumber is { } number ? $"nº {number}" : "sin número";

    // Dirección no enrutable (.invalid, RFC 2606) y única por socio. El
    // email sigue siendo obligatorio y único en la base de datos, pero ya
    // no sirve para entrar: el socio está de baja y el enlace mágico solo
    // se emite para socios activos.
    public static string AnonymousEmail(int memberId) => $"anon-{memberId}@anonimizado.invalid";

    public async Task AnonymizeAsync(
        int memberId, int adminMemberId, bool atMemberRequest = false, CancellationToken ct = default)
    {
        // El plazo se lee antes de abrir la transacción: el proveedor de
        // ajustes usa otro DbContext y no debe quedarse esperando el bloqueo
        // de escritura de SQLite.
        var retentionYears = (await settings.GetAsync(ct)).AnonymizeAfterYears;
        var today = await AssociationClock.TodayAsync(time, settings, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AnonymizeCoreAsync(memberId, adminMemberId, retentionYears, today, atMemberRequest, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task AnonymizeAsync(
        MemberAnonymizationCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var retentionYears = (await settings.GetAsync(ct)).AnonymizeAfterYears;
        var today = await AssociationClock.TodayAsync(time, settings, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // El número de socio escrito para confirmar se revalida aquí: el
        // POST se puede manipular y la página no es la única puerta.
        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == command.MemberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {command.MemberId}.");
        var expected = member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
        if (!string.Equals(
            (command.Confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.NumberMismatch);
        }

        await AnonymizeCoreAsync(
            command.MemberId,
            command.AdminMemberId,
            retentionYears,
            today,
            command.AtMemberRequest,
            ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<int> AnonymizeManyAsync(
        IReadOnlyCollection<int> memberIds,
        int adminMemberId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(memberIds);

        var ids = memberIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        var retentionYears = (await settings.GetAsync(ct)).AnonymizeAfterYears;
        var today = await AssociationClock.TodayAsync(time, settings, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in ids)
        {
            // El botón «Anonimizar todos» solo lista candidatos que ya han
            // superado el plazo: nunca adelanta la anonimización.
            await AnonymizeCoreAsync(id, adminMemberId, retentionYears, today, atMemberRequest: false, ct);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ids.Count;
    }

    private async Task AnonymizeCoreAsync(
        int memberId,
        int adminMemberId,
        int? retentionYears,
        DateOnly today,
        bool atMemberRequest,
        CancellationToken ct)
    {
        var admin = await db.Members
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == adminMemberId, ct)
            ?? throw new MemberAnonymizationException(MemberAnonymizationError.AdminNotFound);

        if (!admin.IsActive || admin.AnonymizedAtUtc is not null)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.AdminNotActive);
        }

        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        // Las cuentas técnicas no son socios: no tienen datos de socio que
        // borrar ni plazo de conservación. Se descartan en los candidatos.
        if (member.IsSystemAccount)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.NotAMember);
        }

        if (member.AnonymizedAtUtc is not null)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.AlreadyAnonymized);
        }

        if (member.LeftOn is not { } leftOn || leftOn > today)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.NotLeft);
        }

        // Sin la marca de petición del exsocio, solo se puede anonimizar
        // cuando la baja ya ha superado el plazo (misma regla que
        // PrivacyCandidates). Si el plazo no está configurado, nadie lo ha
        // superado y hace falta la marca.
        var retentionElapsed = MemberRetention.HasElapsed(leftOn, today, retentionYears);
        if (!retentionElapsed && !atMemberRequest)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.RetentionNotElapsed);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var oldEmail = member.Email;
        var oldFullName = member.FullName;
        var oldAlias = member.Alias;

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
        foreach (var value in payerAliases.Append(oldFullName).Append(oldAlias))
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
            $"{AnonymizedFirstName} {AnonymizedLastName(member.MemberNumber)}";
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
            entry.UpdatedAtUtc = now;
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

        member.FirstName = AnonymizedFirstName;
        member.LastName = AnonymizedLastName(member.MemberNumber);
        member.Alias = null;
        member.Email = AnonymousEmail(member.Id);
        member.Phone = null;
        member.NationalId = null;
        member.Notes = null;
        member.CoHolderName = null;
        // Rastros de actividad de la cuenta: ya no hacen falta.
        member.InvitedAtUtc = null;
        member.LastLoginAtUtc = null;
        // «Fallecimiento» es un dato de salud: no se conserva el motivo.
        member.LeaveReason = null;
        // La sesión abierta deja de valer en la siguiente validación.
        member.SecurityStamp = Guid.NewGuid().ToString("N");
        member.AnonymizedAtUtc = now;
        member.UpdatedAtUtc = now;

        // Sin datos personales en Details: quien lo hizo va por id y la
        // vista resuelve el nombre (o «Exsocio nº X» si también se anonimizó).
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = atMemberRequest
                ? MemberHistoryKind.AnonymizedAtRequest
                : MemberHistoryKind.Anonymized,
            Details = null,
            ByMemberId = admin.Id,
        });
    }
}
