using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

// Puerto de salida de Ledger sobre los movimientos del banco: lo que
// necesitan la clasificación y los justificantes. Lo implementa
// EfLedgerBankTransactionRepository sobre el AsociaDbContext del scope; los
// cambios se guardan con IUnitOfWork. Los movimientos se devuelven con
// seguimiento.
//
// El agregado BankTransaction es de Banking. Cuando Banking tenga su propio
// repositorio (tarea 275), estos métodos pueden pasar a él.
public interface ILedgerBankTransactionRepository
{
    Task<BankTransaction?> FindAsync(int transactionId, CancellationToken ct = default);

    Task<bool> ExistsAsync(int transactionId, CancellationToken ct = default);

    // Pendientes de clasificar con una sugerencia: gastos sin revisar e
    // ingresos marcados como «No es cuota».
    Task<IReadOnlyList<BankTransaction>> ListPendingCategorizationAsync(CancellationToken ct = default);
}
