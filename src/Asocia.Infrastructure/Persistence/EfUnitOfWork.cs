using Asocia.Core.Common;
using Microsoft.EntityFrameworkCore.Storage;

namespace Asocia.Infrastructure.Persistence;

// IUnitOfWork sobre el AsociaDbContext del scope. Scoped: los repositorios
// EF del mismo scope reciben el mismo contexto, así que SaveChangesAsync
// confirma lo que hayan cambiado todos ellos.
public sealed class EfUnitOfWork(AsociaDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default) =>
        new EfUnitOfWorkTransaction(await db.Database.BeginTransactionAsync(ct));

    private sealed class EfUnitOfWorkTransaction(IDbContextTransaction transaction)
        : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken ct = default) =>
            transaction.CommitAsync(ct);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
