using Asocia.Core.Common;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Persistence;

// EfUnitOfWork contra SQLite: transacciones anidadas «de paso» y la
// traducción de la violación de un índice único (tarea 273).
public sealed class EfUnitOfWorkTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task SaveChanges_DuplicateEmail_ThrowsUniqueConstraintException()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        db.Members.Add(TestData.Member(email: "repetida@example.org"));
        await unitOfWork.SaveChangesAsync();

        db.Members.Add(TestData.Member(email: "repetida@example.org"));
        var error = await Assert.ThrowsAsync<UniqueConstraintException>(() => unitOfWork.SaveChangesAsync());
        Assert.IsType<DbUpdateException>(error.InnerException);
    }

    [Fact]
    public async Task SaveChanges_ForeignKeyViolation_IsNotTranslated()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var member = TestData.Member();
        member.RecurringFeeTypeId = 999_999;
        db.Members.Add(member);

        await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.SaveChangesAsync());
    }

    [Fact]
    public async Task BeginTransaction_Nested_IsPassThroughAndOuterDecides()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            Assert.False(unitOfWork.HasActiveTransaction);

            await using var outer = await unitOfWork.BeginTransactionAsync();
            Assert.True(unitOfWork.HasActiveTransaction);
            var outerTransaction = db.Database.CurrentTransaction;

            await using (var inner = await unitOfWork.BeginTransactionAsync())
            {
                Assert.Same(outerTransaction, db.Database.CurrentTransaction);
                db.Members.Add(TestData.Member(email: "dins@example.org"));
                await unitOfWork.SaveChangesAsync();
                await inner.CommitAsync();
            }

            // La de dentro ni confirma ni cierra la de fuera.
            Assert.True(unitOfWork.HasActiveTransaction);
            Assert.Same(outerTransaction, db.Database.CurrentTransaction);

            // Sin CommitAsync de la de fuera, todo se deshace.
        }

        using var check = factory.Services.CreateScope();
        var checkDb = check.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.False(await checkDb.Members.AnyAsync(m => m.Email == "dins@example.org"));
    }

    [Fact]
    public async Task BeginTransaction_WithTransactionOpenedOnContext_IsPassThrough()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        // Como Banking y Ledger, que aún abren la transacción sobre el
        // contexto: el caso de uso de Core trabaja dentro de ella.
        await using var outer = await db.Database.BeginTransactionAsync();
        Assert.True(unitOfWork.HasActiveTransaction);
        await using (var inner = await unitOfWork.BeginTransactionAsync())
        {
            db.Members.Add(TestData.Member(email: "fora@example.org"));
            await unitOfWork.SaveChangesAsync();
            await inner.CommitAsync();
        }

        Assert.Same(outer, db.Database.CurrentTransaction);
        await outer.CommitAsync();
        Assert.False(unitOfWork.HasActiveTransaction);
        Assert.True(await db.Members.AnyAsync(m => m.Email == "fora@example.org"));
    }
}
