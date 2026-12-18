namespace Asocia.Core.Fees;

// Lecturas de los tipos de cuota (adaptador de lectura en Infrastructure).
// El caso de uso FeeTypeService las reenvía tal cual.
public interface IFeeTypeQueryService
{
    Task<FeeTypeList> ListAsync(bool showAll, CancellationToken ct = default);

    Task<FeeTypeValues?> GetAsync(int feeTypeId, CancellationToken ct = default);
}
