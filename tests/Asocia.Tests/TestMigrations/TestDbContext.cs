using Microsoft.EntityFrameworkCore;

namespace Asocia.Tests.TestMigrations;

public sealed class SmokeItem
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

// Contexto solo para probar el DatabaseInitializer con migraciones reales.
// No forma parte de la aplicacion.
public sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options)
{
    public DbSet<SmokeItem> SmokeItems => Set<SmokeItem>();
}
