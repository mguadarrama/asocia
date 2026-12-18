using Asocia.Core.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Asocia.Infrastructure.Persistence;

// IUnitOfWork sobre el AsociaDbContext del scope. Scoped: los repositorios
// EF del mismo scope reciben el mismo contexto, así que SaveChangesAsync
// confirma lo que hayan cambiado todos ellos.
public sealed class EfUnitOfWork(AsociaDbContext db) : IUnitOfWork
{
    // SQLITE_CONSTRAINT_UNIQUE y SQLITE_CONSTRAINT_PRIMARYKEY.
    private const int SqliteConstraintUnique = 2067;
    private const int SqliteConstraintPrimaryKey = 1555;

    public bool HasActiveTransaction => db.Database.CurrentTransaction is not null;

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            return await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw new UniqueConstraintException(ex.InnerException?.Message ?? ex.Message, ex);
        }
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default)
    {
        // Ya hay una abierta (la de quien llama): se trabaja dentro de ella
        // sin abrir otra ni confirmar. Confirma quien la abrió.
        if (HasActiveTransaction)
        {
            return PassThroughTransaction.Instance;
        }

        return new EfUnitOfWorkTransaction(await db.Database.BeginTransactionAsync(ct));
    }

    // La violación de un índice único. Se reconoce por el código extendido
    // de SQLite y, como red, por el texto «UNIQUE» que ya usaban las cuotas
    // mensuales para el mismo fin.
    internal static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqliteException
        {
            SqliteExtendedErrorCode: SqliteConstraintUnique or SqliteConstraintPrimaryKey,
        }
        || ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
        || ex.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase);

    private sealed class EfUnitOfWorkTransaction(IDbContextTransaction transaction)
        : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken ct = default) =>
            transaction.CommitAsync(ct);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }

    private sealed class PassThroughTransaction : IUnitOfWorkTransaction
    {
        public static readonly PassThroughTransaction Instance = new();

        public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
