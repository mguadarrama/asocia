using System.ComponentModel.DataAnnotations;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Cuentas técnicas: pueden entrar con el enlace mágico y administrar la
// aplicación, pero no son socios. No tienen número, cuota ni vida en el
// registro, solo el rol Admin. Aquí viven las escrituras (alta, activar o
// desactivar, borrar y convertir un socio) para que las páginas no
// dupliquen las reglas y se puedan probar sin interfaz.
public static class SystemAccountService
{
    // Nombre visible del administrador que crea el arranque.
    public const string DefaultFirstName = "Administrador";

    public static async Task<(Member? Member, SystemAccountError Error)> CreateAsync(
        AsociaDbContext db,
        TimeProvider time,
        string? firstName,
        string? email,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(time);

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
        if (await db.Members.AnyAsync(m => m.Email == address, ct))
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
        db.Members.Add(account);
        await db.SaveChangesAsync(ct);

        db.MemberRoles.Add(new MemberRole { MemberId = account.Id, Role = AppRole.Admin });
        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = account.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Joined,
        });
        await db.SaveChangesAsync(ct);

        return (account, SystemAccountError.None);
    }

    // Activa o desactiva el acceso de una cuenta técnica. Desactivar la
    // última cuenta con rol Admin dejaría la instalación sin gobierno.
    public static async Task<SystemAccountError> SetActiveAsync(
        AsociaDbContext db,
        TimeProvider time,
        int memberId,
        bool active,
        int? currentMemberId,
        CancellationToken ct = default)
    {
        // Igual que en la baja de socios: la comprobacion del ultimo
        // administrador y la escritura van en la misma transaccion de
        // escritura, abierta antes de contar.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var account = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct);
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

        if (!active && await IsLastActiveAdminAsync(db, memberId, ct))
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
            await db.MagicLinkTokens
                .Where(t => t.MemberId == memberId && t.UsedAtUtc == null)
                .ExecuteUpdateAsync(t => t.SetProperty(x => x.UsedAtUtc, now), ct);
        }

        // Una cuenta técnica siempre conserva el rol Admin.
        if (active && !await db.MemberRoles.AnyAsync(
                r => r.MemberId == memberId && r.Role == AppRole.Admin, ct))
        {
            db.MemberRoles.Add(new MemberRole { MemberId = memberId, Role = AppRole.Admin });
        }

        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = memberId,
            OccurredAtUtc = now,
            Kind = active ? MemberHistoryKind.Rejoined : MemberHistoryKind.Left,
            ByMemberId = currentMemberId,
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return SystemAccountError.None;
    }

    // Borrar solo si la cuenta no ha dejado rastro en la contabilidad ni en
    // la auditoría (pagos, cuotas, apuntes, importaciones o revisiones).
    // Si lo tiene, la única salida es desactivarla.
    public static async Task<SystemAccountError> DeleteAsync(
        AsociaDbContext db,
        int memberId,
        int? currentMemberId,
        CancellationToken ct = default)
    {
        // La comprobacion del ultimo administrador, la de datos enlazados y
        // el borrado van en la misma transaccion de escritura, abierta antes
        // de contar.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var account = await db.Members.FirstOrDefaultAsync(m => m.Id == memberId, ct);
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

        if (await IsLastActiveAdminAsync(db, memberId, ct))
        {
            return SystemAccountError.LastAdmin;
        }

        if (await HasLinkedDataAsync(db, memberId, ct))
        {
            return SystemAccountError.HasLinkedData;
        }

        // Hijos propios de la cuenta (historial, enlaces, roles y alias) se
        // borran con ella. Los datos contables ya se han descartado arriba.
        await db.MemberPayerAliases.Where(a => a.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.MemberRoles.Where(r => r.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.MagicLinkTokens.Where(t => t.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.MemberHistoryEntries.Where(h => h.MemberId == memberId).ExecuteDeleteAsync(ct);
        db.Members.Remove(account);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return SystemAccountError.None;
    }

    // Convierte un socio con rol Admin y sin cuotas, pagos ni apuntes en
    // cuenta técnica: pierde número, cuota y fechas de socio. Es el camino
    // para el administrador inicial de las instalaciones que ya existen.
    public static async Task<SystemAccountError> ConvertAsync(
        AsociaDbContext db,
        TimeProvider time,
        int memberId,
        CancellationToken ct = default)
    {
        var member = await db.Members
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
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

        if (await HasMemberDataAsync(db, memberId, ct))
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
            db.MemberRoles.Remove(role);
        }

        await db.MemberPayerAliases.Where(a => a.MemberId == memberId).ExecuteDeleteAsync(ct);

        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = memberId,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.DataChanged,
            Details = "Cuenta técnica",
        });
        await db.SaveChangesAsync(ct);
        return SystemAccountError.None;
    }

    // Lo que la ficha necesita para enseñar (o no) el botón de convertir.
    public static async Task<bool> CanConvertAsync(
        AsociaDbContext db, int memberId, CancellationToken ct = default)
    {
        var member = await db.Members
            .AsNoTracking()
            .Include(m => m.Roles)
            .FirstOrDefaultAsync(m => m.Id == memberId, ct);
        return member is not null
            && !member.IsSystemAccount
            && member.IsActive
            && member.AnonymizedAtUtc is null
            && member.Roles.Any(r => r.Role == AppRole.Admin)
            && !await HasMemberDataAsync(db, memberId, ct);
    }

    public static async Task<bool> IsLastActiveAdminAsync(
        AsociaDbContext db, int memberId, CancellationToken ct = default)
    {
        var isAdmin = await db.MemberRoles
            .AnyAsync(r => r.MemberId == memberId && r.Role == AppRole.Admin, ct);
        if (!isAdmin)
        {
            return false;
        }

        return !await db.MemberRoles.AnyAsync(
            r => r.Role == AppRole.Admin
                && r.MemberId != memberId
                && db.Members.Any(m => m.Id == r.MemberId && m.LeftOn == null),
            ct);
    }

    private static async Task<bool> HasMemberDataAsync(
        AsociaDbContext db, int memberId, CancellationToken ct = default) =>
        await db.FeeCharges.AnyAsync(c => c.MemberId == memberId, ct)
        || await db.FeePayments.AnyAsync(
            p => p.RecordedByMemberId == memberId || p.FeeCharge!.MemberId == memberId, ct)
        || await db.CashEntries.AnyAsync(e => e.CreatedByMemberId == memberId, ct)
        // El capital social tambien es dinero de la ficha: un socio con
        // aportaciones no se convierte en cuenta tecnica.
        || await db.CapitalContributions.AnyAsync(c => c.MemberId == memberId, ct);

    private static async Task<bool> HasLinkedDataAsync(
        AsociaDbContext db, int memberId, CancellationToken ct = default) =>
        await HasMemberDataAsync(db, memberId, ct)
        || await db.BankStatementImports.AnyAsync(i => i.ImportedByMemberId == memberId, ct)
        || await db.BankTransactions.AnyAsync(t => t.ReviewedByMemberId == memberId, ct)
        || await db.CategoryRules.AnyAsync(r => r.CreatedByMemberId == memberId, ct)
        // Quien apunto movimientos de capital de otros socios no se borra:
        // la clave foranea es Restrict.
        || await db.CapitalContributions.AnyAsync(c => c.RecordedByMemberId == memberId, ct)
        || await db.MemberHistoryEntries.AnyAsync(h => h.ByMemberId == memberId, ct);
}
