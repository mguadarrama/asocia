namespace Asocia.Core.Ledger;

// Puerto de salida del agregado SupportingDocument (el registro del
// justificante; el fichero va por IDocumentStorage). Lo implementa
// EfSupportingDocumentRepository sobre el AsociaDbContext del scope; los
// cambios se guardan con IUnitOfWork. Se devuelven con seguimiento.
public interface ISupportingDocumentRepository
{
    Task<SupportingDocument?> FindAsync(int documentId, CancellationToken ct = default);

    void Add(SupportingDocument document);

    void Remove(SupportingDocument document);
}
