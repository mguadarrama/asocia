using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;

namespace Asocia.Infrastructure.Members;

// Fachada estática de SystemAccountManager (Core) para quien solo tiene un
// AsociaDbContext: el arranque del primer administrador
// (BootstrapAdminInitializer, módulo Auth) y los tests. Monta el caso de uso
// con sus adaptadores EF sobre ese contexto; las reglas viven en Core.
// Cuando Auth pase a Core (tarea 276), se puede retirar.
public static class SystemAccountService
{
    // Nombre visible del administrador que crea el arranque.
    public const string DefaultFirstName = SystemAccountManager.DefaultFirstName;

    public static Task<(Member? Member, SystemAccountError Error)> CreateAsync(
        AsociaDbContext db,
        TimeProvider time,
        string? firstName,
        string? email,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(time);
        return Create(db, time).CreateAsync(firstName, email, ct);
    }

    public static Task<SystemAccountError> SetActiveAsync(
        AsociaDbContext db,
        TimeProvider time,
        int memberId,
        bool active,
        int? currentMemberId,
        CancellationToken ct = default) =>
        Create(db, time).SetActiveAsync(memberId, active, currentMemberId, ct);

    public static Task<SystemAccountError> DeleteAsync(
        AsociaDbContext db,
        int memberId,
        int? currentMemberId,
        CancellationToken ct = default) =>
        Create(db, TimeProvider.System).DeleteAsync(memberId, currentMemberId, ct);

    public static Task<SystemAccountError> ConvertAsync(
        AsociaDbContext db,
        TimeProvider time,
        int memberId,
        CancellationToken ct = default) =>
        Create(db, time).ConvertAsync(memberId, ct);

    public static Task<bool> CanConvertAsync(
        AsociaDbContext db, int memberId, CancellationToken ct = default) =>
        Create(db, TimeProvider.System).CanConvertAsync(memberId, ct);

    private static SystemAccountManager Create(AsociaDbContext db, TimeProvider time) =>
        new(new EfMemberRepository(db), new EfMemberRoleRepository(db), new EfUnitOfWork(db), time);
}
