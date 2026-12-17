using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Alta y edición completas del socio: ficha, cuota mensual e invitación.
// Reutiliza IMemberRegistryService para las escrituras y las reglas, y los
// servicios de cuotas y de emails para lo que pertenece a otros módulos.
public sealed class MemberEnrollmentService(
    AsociaDbContext db,
    TimeProvider time,
    IAssociationSettingsProvider settings,
    IMemberRegistryService registry,
    IRecurringFeeService recurring,
    IMemberInvitationService invitations) : IMemberEnrollmentService
{
    public async Task<Member> RegisterAsync(
        MemberRegistrationCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await EnsureRecurringFeeValidAsync(command.Member, ct);
        var member = await registry.CreateAsync(command.Member, ct);

        // La cuota mensual se guarda con el alta (CreateAsync persiste la
        // entidad entera) y se generan sus meses.
        if (member.RecurringFeeTypeId.HasValue)
        {
            await recurring.EnsureChargesAsync(await TodayAsync(ct), ct);
        }

        // Alta con invitación marcada: el socio recibe el aviso para entrar.
        // Si no se puede invitar (sin base URL, por ejemplo), el alta queda
        // igualmente hecha; la invitación se puede reenviar desde la ficha.
        if (command.SendInvitation)
        {
            await invitations.InviteAsync(member.Id, ct);
        }

        return member;
    }

    public async Task UpdateRegistrationAsync(
        MemberUpdateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Se leen los valores anteriores antes de guardar: deciden si hay
        // que generar meses de cuota o invitar al email nuevo.
        var tracked = await db.Members
            .FirstOrDefaultAsync(m => m.Id == command.MemberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {command.MemberId}.");

        await EnsureRecurringFeeValidAsync(command.Values, ct);
        var oldEmail = tracked.Email;
        var oldFeeTypeId = tracked.RecurringFeeTypeId;
        var oldAmount = tracked.RecurringFeeAmount;
        var oldJoinedOn = tracked.JoinedOn;

        await registry.UpdateAsync(
            command.MemberId,
            command.Values,
            ct,
            actorIsBoard: command.ActorIsBoard,
            byMemberId: command.ByMemberId);

        // El registro no toca la cuota mensual (vive en otro módulo): se
        // guarda aquí mismo. Si cambia la cuota o la fecha de alta, se
        // generan los meses que falten.
        tracked.RecurringFeeTypeId = command.Values.RecurringFeeTypeId;
        tracked.RecurringFeeAmount = command.Values.RecurringFeeAmount;
        await db.SaveChangesAsync(ct);

        if (command.Values.RecurringFeeTypeId.HasValue
            && (command.Values.RecurringFeeTypeId != oldFeeTypeId
                || command.Values.RecurringFeeAmount != oldAmount
                || command.Values.JoinedOn != oldJoinedOn))
        {
            await recurring.EnsureChargesAsync(await TodayAsync(ct), ct);
        }

        // Si el email ha cambiado y la casilla está marcada, se invita al
        // email nuevo. Sin cambio de email no se invita, aunque esté marcada.
        if (command.SendInvitation
            && !string.Equals(oldEmail, command.Values.Email, StringComparison.Ordinal))
        {
            await invitations.InviteAsync(command.MemberId, ct);
        }
    }

    // Cuota mensual del socio: el tipo tiene que ser uno de los mensuales
    // activos y el importe propio, si lo hay, positivo y con dos decimales.
    // La página lo valida para enseñar el error en el campo; el servicio lo
    // revalida porque el POST se puede manipular.
    private async Task EnsureRecurringFeeValidAsync(Member values, CancellationToken ct)
    {
        var violations = new List<MemberRuleViolation>();

        if (values.RecurringFeeTypeId is { } feeTypeId
            && !await db.FeeTypes.AnyAsync(
                t => t.Id == feeTypeId
                    && t.IsActive
                    && t.Kind == FeeKind.Periodic
                    && t.Period == FeePeriod.Monthly,
                ct))
        {
            violations.Add(new(
                nameof(Member.RecurringFeeTypeId), MemberRuleCode.RecurringFeeTypeInvalid));
        }

        if (values.RecurringFeeAmount is { } amount)
        {
            if (amount <= 0)
            {
                violations.Add(new(
                    nameof(Member.RecurringFeeAmount), MemberRuleCode.RecurringFeeAmountPositive));
            }
            else if (MoneyRules.HasMoreThanTwoDecimals(amount))
            {
                violations.Add(new(
                    nameof(Member.RecurringFeeAmount), MemberRuleCode.RecurringFeeAmountDecimals));
            }
        }

        if (violations.Count > 0)
        {
            throw new MemberValidationException(violations);
        }
    }

    private Task<DateOnly> TodayAsync(CancellationToken ct) =>
        AssociationClock.TodayAsync(time, settings, ct);
}
