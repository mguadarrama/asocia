namespace Asocia.Core.Members;

// Puerto de salida de los movimientos de capital social. Los cambios se
// guardan con IUnitOfWork.
public interface ICapitalContributionRepository
{
    // Movimiento del socio, con seguimiento, o null si no existe o es de
    // otro socio.
    Task<CapitalContribution?> FindAsync(int memberId, int contributionId, CancellationToken ct = default);

    // Saldo del socio: suma de sus movimientos (0 si no tiene).
    Task<decimal> GetBalanceAsync(int memberId, CancellationToken ct = default);

    void Add(CapitalContribution contribution);

    void Remove(CapitalContribution contribution);
}
