namespace Asocia.Core.Ledger;

// Lecturas de los justificantes (adaptador de lectura en Infrastructure). El
// caso de uso SupportingDocumentService las reenvía tal cual.
public interface ISupportingDocumentQueryService
{
    Task<SupportingDocumentItem?> GetAsync(int id, CancellationToken ct = default);

    // El fichero para descargar, con su ficha. Null si no existe el registro
    // o el fichero.
    Task<SupportingDocumentFileContent?> OpenAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<SupportingDocumentItem>> ListPendingAsync(CancellationToken ct = default);

    Task<IReadOnlyList<SupportingDocumentItem>> ListForBankTransactionAsync(
        int bankTransactionId, CancellationToken ct = default);

    Task<IReadOnlyList<SupportingDocumentItem>> ListForCashEntryAsync(
        int cashEntryId, CancellationToken ct = default);

    // Movimientos que pueden corresponder al justificante. Lanza
    // SupportingDocumentException (NotFound) si no existe.
    Task<IReadOnlyList<SupportingDocumentProposal>> ProposeAsync(
        int id, CancellationToken ct = default);
}
