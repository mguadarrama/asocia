using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Asocia.Infrastructure.Persistence;

// Solo para que `dotnet ef` pueda crear el contexto al generar
// migraciones. No se usa en tiempo de ejecucion.
public sealed class AsociaDbContextFactory : IDesignTimeDbContextFactory<AsociaDbContext>
{
    public AsociaDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options);
}
