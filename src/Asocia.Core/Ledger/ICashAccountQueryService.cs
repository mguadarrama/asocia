namespace Asocia.Core.Ledger;

// Lecturas de las cajas (adaptador de lectura en Infrastructure). El caso de
// uso CashAccountService las reenvía tal cual.
public interface ICashAccountQueryService
{
    // Todas las cajas por nombre, con su saldo actual en una sola consulta
    // de sumas.
    Task<IReadOnlyList<CashAccountRow>> ListAsync(CancellationToken ct = default);

    Task<CashAccountItem?> GetAsync(int id, CancellationToken ct = default);
}
