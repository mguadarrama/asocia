namespace Asocia.Core.Ledger;

// Puerto de salida de los ficheros de los justificantes. La implementación
// los guarda en <DataPath>/uploads/documents. Los nombres los genera el caso
// de uso (aleatorios); la implementación nunca sale de su carpeta aunque el
// nombre guardado en la base de datos se haya manipulado.
public interface IDocumentStorage
{
    // Escribe un fichero nuevo. Falla si ya existe uno con ese nombre.
    Task SaveAsync(string storedFileName, byte[] content, CancellationToken ct = default);

    // Abre el fichero para leerlo, o null si ya no está.
    Stream? OpenRead(string storedFileName);

    // Borra el fichero si existe. No falla nunca: un fichero que no se puede
    // borrar no puede tumbar la operación.
    void DeleteQuietly(string storedFileName);
}
