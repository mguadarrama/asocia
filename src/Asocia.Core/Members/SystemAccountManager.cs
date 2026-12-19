using System.ComponentModel.DataAnnotations;
using Asocia.Core.Common;
using Asocia.Core.Settings;

namespace Asocia.Core.Members;

// Cuentas técnicas: pueden entrar con el enlace mágico y administrar la
// aplicación, pero no son socios. No tienen número, cuota ni vida en el
// registro, solo el rol Admin. Aquí viven las escrituras (alta, activar o
// desactivar, borrar y convertir un socio) para que las reglas no se
// dupliquen y se puedan probar sin base de datos.
//
// Lo usan el registro de socios (convertir), Ajustes → Roles
// (SystemAccountManagementService), la ficha del socio (CanConvertAsync,
// desde MemberDirectoryService) y el arranque del primer administrador
// (BootstrapAdminInitializer).
public sealed class SystemAccountManager(
    IMemberRepository members,
    IMemberRoleRepository roles,
    IUnitOfWork unitOfWork,
    TimeProvider time)
{
    // Nombre visible del administrador que crea el arranque.
    public const string DefaultFirstName = "Administrador";

    public async Task<(Member? Member, SystemAccountError Error)> CreateAsync(
        string? firstName, string? email, CancellationToken ct = default)
    {
        var name = (firstName ?? "").Trim();
        if (name.Length == 0)
        {
            return (null, SystemAccountError.NameRequired);
        }

        if (name.Length > 100)
        {
            return (null, SystemAccountError.NameTooLong);
        }

        var address = (email ?? "").Trim().ToLowerInvariant();
        if (address.Length == 0)
        {
            return (null, SystemAccountError.EmailRequired);
        }

        if (address.Length > 254 || !new EmailAddressAttribute().IsValid(address))
        {
            return (null, SystemAccountError.InvalidEmail);
        }

        // El email es único entre todos los Members (socios y cuentas).
        if (await members.EmailExistsAsync(address, ct: ct))
        {
            return (null, SystemAccountError.EmailTaken);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var account = new Member
        {
            IsSystemAccount = true,
            MemberNumber = null,
            FirstName = name,
            LastName = "",
            Email = address,
            // JoinedOn no es nullable en la base de datos: una cuenta
            // técnica guarda su fecha de creación y no se muestra.
            JoinedOn = DateOnly.FromDateTime(now),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        members.Add(account);
        await unitOfWork.SaveChangesAsync(ct);

        roles.Add(new MemberRole { MemberId = account.Id, Role = AppRole.Admin });
        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = account.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Joined,
        });
        await unitOfWork.SaveChangesAsync(ct);

        return (account, SystemAccountError.None);
    }

    // Activa o desactiva el acceso de una cuenta técnica. Desactivar la
    // última cuenta con rol Admin dejaría la instalación sin gobierno.
    public async Task<SystemAccountError> SetActiveAsync(
        int memberId, bool active, int? currentMemberId, CancellationToken ct = default)
    {
        // Igual que en la baja de socios: la comprobacion del ultimo
        // administrador y la escritura van en la misma transaccion de
        // escritura, abierta antes de contar.
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var account = await members.FindAsync(memberId, ct);
        if (account is null)
        {
            return SystemAccountError.NotFound;
        }

        if (!account.IsSystemAccount)
        {
            return SystemAccountError.NotSystemAccount;
        }

        if (!active && currentMemberId == memberId)
        {
            return SystemAccountError.OwnAccount;
        }

        if (account.IsActive == active)
        {
            return SystemAccountError.None;
        }

        if (!active && await IsLastActiveAdminAsync(memberId, ct))
        {
            return SystemAccountError.LastAdmin;
        }

        var now = time.GetUtcNow().UtcDateTime;
        account.LeftOn = active ? null : DateOnly.FromDateTime(now);
        account.LeaveReason = null;
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        account.UpdatedAtUtc = now;

        // Desactivar quita el acceso: los enlaces magicos pendientes se
        // revocan en la misma transaccion, para que no sobrevivan si la
        // cuenta se vuelve a activar antes de que caduquen.
        if (!active)
        {
            await members.RevokePendingMagicLinksAsync(memberId, now, ct);
        }

        // Una cuenta técnica siempre conserva el rol Admin.
        if (active && !await roles.IsAdminAsync(memberId, ct))
        {
            roles.Add(new MemberRole { MemberId = memberId, Role = AppRole.Admin });
        }

        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = memberId,
            OccurredAtUtc = now,
            Kind = active ? MemberHistoryKind.Rejoined : MemberHistoryKind.Left,
            ByMemberId = currentMemberId,
        });
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return SystemAccountError.None;
    }

    // Borrar solo si la cuenta no ha dejado rastro en la contabilidad ni en
    // la auditoría (pagos, cuotas, apuntes, importaciones o revisiones).
    // Si lo tiene, la única salida es desactivarla.
    public async Task<SystemAccountError> DeleteAsync(
        int memberId, int? currentMemberId, CancellationToken ct = default)
    {
        // La comprobacion del ultimo administrador, la de datos enlazados y
        // el borrado van en la misma transaccion de escritura, abierta antes
        // de contar.
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var account = await members.FindAsync(memberId, ct);
        if (account is null)
        {
            return SystemAccountError.NotFound;
        }

        if (!account.IsSystemAccount)
        {
            return SystemAccountError.NotSystemAccount;
        }

        if (currentMemberId == memberId)
        {
            return SystemAccountError.OwnAccount;
        }

        if (await IsLastActiveAdminAsync(memberId, ct))
        {
            return SystemAccountError.LastAdmin;
        }

        if (await members.HasLinkedDataAsync(memberId, ct))
        {
            return SystemAccountError.HasLinkedData;
        }

        // Hijos propios de la cuenta (historial, enlaces, roles y alias) se
        // borran con ella. Los datos contables ya se han descartado arriba.
        await members.RemoveWithOwnedRowsAsync(account, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return SystemAccountError.None;
    }

    // Convierte un socio con rol Admin y sin cuotas, pagos ni apuntes en
    // cuenta técnica: pierde número, cuota y fechas de socio. Es el camino
    // para el administrador inicial de las instalaciones que ya existen.
    public async Task<SystemAccountError> ConvertAsync(int memberId, CancellationToken ct = default)
    {
        var member = await members.FindWithRolesAsync(memberId, ct);
        if (member is null)
        {
            return SystemAccountError.NotFound;
        }

        if (member.IsSystemAccount)
        {
            return SystemAccountError.AlreadySystemAccount;
        }

        if (member.AnonymizedAtUtc is not null || !member.IsActive)
        {
            return SystemAccountError.NotFound;
        }

        if (member.Roles.All(r => r.Role != AppRole.Admin))
        {
            return SystemAccountError.NotAdmin;
        }

        if (await members.HasMemberDataAsync(memberId, ct))
        {
            return SystemAccountError.MemberHasData;
        }

        var now = time.GetUtcNow().UtcDateTime;

        // El número queda libre para un socio real; la cuota y las fechas de
        // socio desaparecen. JoinedOn sigue siendo obligatorio en la base de
        // datos: guarda la fecha de creación de la cuenta técnica.
        member.IsSystemAccount = true;
        member.MemberNumber = null;
        member.RecurringFeeTypeId = null;
        member.RecurringFeeAmount = null;
        member.JoinedOn = DateOnly.FromDateTime(now);
        member.LeftOn = null;
        member.LeaveReason = null;
        member.SecurityStamp = Guid.NewGuid().ToString("N");
        member.UpdatedAtUtc = now;

        foreach (var role in member.Roles.Where(r => r.Role != AppRole.Admin).ToList())
        {
            roles.Remove(role);
        }

        await members.DeletePayerAliasesAsync(memberId, ct);

        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = memberId,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.DataChanged,
            Details = "Cuenta técnica",
        });
        await unitOfWork.SaveChangesAsync(ct);
        return SystemAccountError.None;
    }

    // Lo que la ficha necesita para enseñar (o no) el botón de convertir.
    public async Task<bool> CanConvertAsync(int memberId, CancellationToken ct = default)
    {
        var member = await members.FindWithRolesUntrackedAsync(memberId, ct);
        return member is not null
            && !member.IsSystemAccount
            && member.IsActive
            && member.AnonymizedAtUtc is null
            && member.Roles.Any(r => r.Role == AppRole.Admin)
            && !await members.HasMemberDataAsync(memberId, ct);
    }

    // La misma regla que IRoleAssignmentService.IsLastActiveAdminAsync, con
    // el mismo puerto: dentro de la transacción abierta por quien llama.
    private async Task<bool> IsLastActiveAdminAsync(int memberId, CancellationToken ct) =>
        await roles.IsAdminAsync(memberId, ct)
        && !await roles.AnyOtherActiveAdminAsync(memberId, ct);
}
