using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Borra los datos personales de un exsocio conservando la contabilidad.
//
// Qué NO toca: cuotas (FeeCharge), pagos (FeePayment), movimientos del
// banco (BankTransaction) ni apuntes de caja (CashEntry). La ley obliga a
// conservar la contabilidad unos años y queda asociada a «Exsocio nº X».
// Tampoco reescribe el texto original del banco (Movement/Details): es el
// justificante que devolvió la entidad y puede contener el nombre del
// ordenante. Se documenta aquí para que quede claro en la revisión de
// privacidad.
public sealed class MemberAnonymizer(AsociaDbContext db, TimeProvider time) : IMemberAnonymizer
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

    public async Task AnonymizeAsync(int memberId, int adminMemberId, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await AnonymizeCoreAsync(memberId, adminMemberId, ct);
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

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var id in ids)
        {
            await AnonymizeCoreAsync(id, adminMemberId, ct);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return ids.Count;
    }

    private async Task AnonymizeCoreAsync(int memberId, int adminMemberId, CancellationToken ct)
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

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        if (member.LeftOn is not { } leftOn || leftOn > today)
        {
            throw new MemberAnonymizationException(MemberAnonymizationError.NotLeft);
        }

        var now = time.GetUtcNow().UtcDateTime;
        var oldEmail = member.Email;

        // Hijos del socio: alias de pagador y roles. Se borran antes de
        // guardar el socio para que no quede ninguna referencia personal.
        await db.MemberPayerAliases
            .Where(a => a.MemberId == memberId)
            .ExecuteDeleteAsync(ct);
        await db.MemberRoles
            .Where(r => r.MemberId == memberId)
            .ExecuteDeleteAsync(ct);

        // Todos los emails dirigidos a la dirección antigua: los pendientes
        // y fallidos, y también los ya enviados. La cola no es un libro
        // contable; conservar una fila con la dirección del exsocio sería
        // dejar un dato personal en la base de datos.
        if (oldEmail is not null)
        {
            await db.OutboxMessages
                .Where(o => o.ToAddress == oldEmail)
                .ExecuteDeleteAsync(ct);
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

        member.FirstName = AnonymizedFirstName;
        member.LastName = AnonymizedLastName(member.MemberNumber);
        member.Alias = null;
        member.Email = AnonymousEmail(member.Id);
        member.Phone = null;
        member.NationalId = null;
        member.BirthDate = null;
        member.Address = null;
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

        db.MemberHistoryEntries.Add(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Anonymized,
            Details = admin.FullName,
            ByMemberId = admin.Id,
        });
    }
}
