namespace Asocia.Core.Ledger;

// Configuracion de los justificantes (seccion "Asocia:SupportingDocuments").
// El limite se puede cambiar por instalacion sin tocar el codigo.
public sealed class SupportingDocumentOptions
{
    public long MaxBytes { get; set; } = SupportingDocumentFile.DefaultMaxBytes;
}
