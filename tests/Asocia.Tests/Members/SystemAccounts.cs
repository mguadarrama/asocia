using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Infrastructure.Settings;

namespace Asocia.Tests.Members;

// Monta SystemAccountManager (Core) con sus adaptadores EF sobre un
// AsociaDbContext concreto, para los tests que preparan cuentas técnicas o
// compiten con dos contextos. Sustituye a la fachada estática
// SystemAccountService, retirada en la tarea 276.
internal static class SystemAccounts
{
    public static SystemAccountManager Over(AsociaDbContext db, TimeProvider? time = null) =>
        new(new EfMemberRepository(db), new EfMemberRoleRepository(db), new EfUnitOfWork(db), time ?? TimeProvider.System);
}
