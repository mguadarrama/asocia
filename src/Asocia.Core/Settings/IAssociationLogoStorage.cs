namespace Asocia.Core.Settings;

// Puerto de salida del fichero del logo. La implementación lo guarda en
// <DataPath>/uploads, que es donde lo busca el endpoint que lo sirve.
public interface IAssociationLogoStorage
{
    // Escribe el fichero con ese nombre (sin carpetas).
    Task SaveAsync(string fileName, byte[] content, CancellationToken ct = default);

    // Borra el fichero si existe. No falla nunca: un logo antiguo que no se
    // puede borrar no debe deshacer un guardado correcto. Ignora los nombres
    // vacíos o con carpetas.
    void DeleteQuietly(string? fileName);
}
