using Asocia.Core.Members;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Members;

// Filtro central de cuentas técnicas. Todo lo que trate «socios» (listados,
// exportaciones, contadores, cuotas, emparejador, caja) tiene que pasar por
// aquí: así una cuenta técnica nunca aparece donde se espera un socio y la
// fase de asambleas podrá reutilizar el mismo criterio.
public static class MemberQueryExtensions
{
    public static IQueryable<Member> OnlyRealMembers(this IQueryable<Member> members) =>
        members.Where(m => !m.IsSystemAccount);

    public static IQueryable<Member> OnlySystemAccounts(this IQueryable<Member> members) =>
        members.Where(m => m.IsSystemAccount);
}
