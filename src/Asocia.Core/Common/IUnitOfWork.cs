namespace Asocia.Core.Common;

// Puerto de salida para confirmar los cambios de un caso de uso. Lo
// implementa EfUnitOfWork sobre el AsociaDbContext del scope, así que los
// repositorios del mismo scope comparten los cambios pendientes.
//
// Los casos de uso no llaman a SaveChanges de cada repositorio: cargan,
// modifican las entidades y confirman todo junto con SaveChangesAsync.
public interface IUnitOfWork
{
    // Guarda todos los cambios pendientes. Devuelve el número de filas
    // afectadas, igual que EF. Si la base de datos rechaza el guardado por
    // una restricción única, lanza UniqueConstraintException; cualquier
    // otro error sale tal cual.
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    // Cierto si en el scope ya hay una transacción abierta, sea de un caso
    // de uso (con BeginTransactionAsync) o de un servicio que todavía la
    // abre por su cuenta sobre el mismo contexto.
    bool HasActiveTransaction { get; }

    // Abre una transacción explícita. En SQLite es de escritura desde el
    // principio (BEGIN IMMEDIATE), así que las lecturas que van dentro ya
    // están serializadas con las de otras transacciones. Si no se llama a
    // CommitAsync antes de DisposeAsync, se deshace.
    //
    // Admite anidamiento: si ya hay una transacción abierta en el scope
    // (HasActiveTransaction), devuelve una transacción «de paso» cuyo
    // CommitAsync y DisposeAsync no hacen nada. Manda la de fuera: es la
    // que confirma o deshace todo.
    //
    // IAssociationSettingsProvider abre su propio DbContext y puede crear
    // la fila de ajustes: se consulta antes de abrir la transacción.
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default);
}

// Transacción abierta con IUnitOfWork.BeginTransactionAsync. Se usa con
// «await using»: sin CommitAsync, DisposeAsync la deshace.
public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
}
