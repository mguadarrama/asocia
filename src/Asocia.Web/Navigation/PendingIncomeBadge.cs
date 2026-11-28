using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Web.Navigation;

// Ingresos pendientes de revisar en todas las cuentas: el mismo criterio
// que la portada y la pagina de Revisar ingresos.
public sealed class PendingIncomeBadge(AsociaDbContext db) : INavigationBadge
{
    public async Task<int?> GetCountAsync(HttpContext context, CancellationToken cancellationToken)
    {
        _ = context;
        return await db.BankTransactions.CountAsync(
            t => t.Status == BankTransactionStatus.Unreviewed && t.Amount > 0,
            cancellationToken);
    }
}
