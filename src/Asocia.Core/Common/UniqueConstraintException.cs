namespace Asocia.Core.Common;

// La base de datos ha rechazado un guardado porque rompe una restricción
// única (un índice único). La lanza IUnitOfWork.SaveChangesAsync en lugar
// de la excepción propia del proveedor, para que los casos de uso de Core
// la reconozcan sin depender de EF Core.
//
// Los cambios que se intentaban guardar siguen pendientes en el scope:
// quien la captura decide si los descarta (por ejemplo, porque otra
// petición creó la misma fila a la vez) o la traduce a su propio código.
public sealed class UniqueConstraintException : Exception
{
    public UniqueConstraintException()
        : base("La base de datos ha rechazado un valor repetido.")
    {
    }

    public UniqueConstraintException(string message)
        : base(message)
    {
    }

    public UniqueConstraintException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
