using Asocia.Core.Banking;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Web.Navigation;

// Movimientos pendientes de clasificar en todas las cuentas: gastos sin
// revisar e ingresos marcados como «No es cuota», igual que ClassifyModel.
public sealed class PendingClassificationBadge(AsociaDbContext db) : INavigationBadge
{
    public async Task<int?> GetCountAsync(HttpContext context, CancellationToken cancellationToken)
    {
        _ = context;
        return await db.BankTransactions.CountAsync(
            t => (t.Amount < 0 && t.Status == BankTransactionStatus.Unreviewed)
                || (t.Amount > 0 && t.Status == BankTransactionStatus.NotAFee),
            cancellationToken);
    }
}
