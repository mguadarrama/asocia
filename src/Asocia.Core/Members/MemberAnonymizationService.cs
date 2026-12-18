using System.Globalization;
using Asocia.Core.Common;
using Asocia.Core.Settings;

namespace Asocia.Core.Members;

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
// Sí limpia las copias que la propia aplicación hizo de esos datos (lo hace
// IMemberPersonalDataEraser): la descripción de los apuntes de caja, la
// cola de emails, las reglas de clasificación aprendidas, el historial de
// otros socios y la copia del socio que guardan los recibos (nombre y NIF;
// el motivo de anulación también, porque es texto libre escrito por una
// persona). Los recibos son la única excepción a «la copia de datos del
// recibo no cambia»: se conserva todo lo demás (número, importe, periodo,
// fechas, forma de pago, estado y datos de la entidad).
public sealed class MemberAnonymizationService(
    IMemberRepository members,
    IMemberPersonalDataEraser eraser,
    IUnitOfWork unitOfWork,
    IAssociationSettingsProvider settings,
    IAssociationClock clock,
    TimeProvider time) : IMemberAnonymizer
{
    public async Task AnonymizeAsync(
        int memberId, int adminMemberId, bool atMemberRequest = false, CancellationToken ct = default)
    {
        // El plazo y la fecha se leen antes de abrir la transacción: el
        // proveedor de ajustes usa otro DbContext y no debe quedarse
        // esperando el bloqueo de escritura de SQLite.
        var retentionYears = (await settings.GetAsync(ct)).AnonymizeAfterYears;
        var today = await clock.TodayAsync(ct);

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await AnonymizeCoreAsync(memberId, adminMemberId, retentionYears, today, atMemberRequest, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task AnonymizeAsync(
        MemberAnonymizationCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var retentionYears = (await settings.GetAsync(ct)).AnonymizeAfterYears;
        var today = await clock.TodayAsync(ct);

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        // El número de socio escrito para confirmar se revalida aquí: el
        // POST se puede manipular y la página no es la única puerta.
        var member = await members.FindAsync(command.MemberId, ct)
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
        await unitOfWork.SaveChangesAsync(ct);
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
        var today = await clock.TodayAsync(ct);

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        foreach (var id in ids)
        {
            // El botón «Anonimizar todos» solo lista candidatos que ya han
            // superado el plazo: nunca adelanta la anonimización.
            await AnonymizeCoreAsync(id, adminMemberId, retentionYears, today, atMemberRequest: false, ct);
        }

        await unitOfWork.SaveChangesAsync(ct);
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
        var admin = await members.FindUntrackedAsync(adminMemberId, ct)
            ?? throw new MemberAnonymizationException(MemberAnonymizationError.AdminNotFound);

        if (!admin.IsActive || admin.AnonymizedAtUtc is not null)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.AdminNotActive);
        }

        var member = await members.FindAsync(memberId, ct)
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

        // Las copias fuera de la ficha se buscan con los datos de antes.
        await eraser.EraseAsync(
            new MemberErasure(
                member.Id,
                member.MemberNumber,
                member.Email,
                member.FullName,
                member.Alias,
                now),
            ct);

        member.FirstName = MemberAnonymization.AnonymizedFirstName;
        member.LastName = MemberAnonymization.AnonymizedLastName(member.MemberNumber);
        member.Alias = null;
        member.Email = MemberAnonymization.AnonymousEmail(member.Id);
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
        members.AddHistoryEntry(new MemberHistoryEntry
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
