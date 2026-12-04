using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Asocia.Tests.Persistence;

// La migracion del capital social anade la columna EntityKind a los ajustes
// (las instalaciones que ya existen se quedan como asociaciones) y la tabla
// de movimientos. Los nombres de migracion se leen de la cadena, nunca se
// fijan a mano.
public sealed class CapitalMigrationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task ExistingInstallation_BecomesAssociation_AndGetsTheCapitalTable()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        string previous;
        using (var db = new AsociaDbContext(options))
        {
            var migrations = db.Database.GetMigrations().ToList();
            var capital = migrations
                .Select((id, index) => (id, index))
                .Single(m => m.id.Contains("AddCapitalSocial", StringComparison.Ordinal));
            previous = migrations[capital.index - 1];
            await db.GetService<IMigrator>().MigrateAsync(previous);

            // Ajustes de una instalacion anterior a la cooperativa: la fila
            // se escribe con SQL crudo porque el modelo ya tiene EntityKind.
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO AssociationSettings (Id, Name, DefaultCulture, TimeZoneId, UpdatedAtUtc) VALUES (1, 'Entidad inventada', 'es', 'Europe/Madrid', '2026-01-01 00:00:00')");
        }

        SqliteConnection.ClearAllPools();

        using (var db = new AsociaDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync();

            var settings = await db.AssociationSettings.SingleAsync(s => s.Id == 1);
            Assert.Equal(EntityKind.Association, settings.EntityKind);
            Assert.Equal("Entidad inventada", settings.Name);

            var columns = await db.Database
                .SqlQueryRaw<string>(
                    "SELECT name AS Value FROM pragma_table_info('CapitalContributions') WHERE name IN ('MemberId', 'EntryDate', 'Amount', 'Concept', 'RecordedByMemberId', 'CreatedAtUtc')")
                .ToListAsync();
            Assert.Equal(6, columns.Count);
        }
    }

    // Una fila nueva de ajustes sin EntityKind explicito sale como
    // asociacion: el valor por defecto tambien vale para las altas.
    [Fact]
    public async Task NewSettingsRow_DefaultsToAssociation()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        using (var db = new AsociaDbContext(options))
        {
            await db.GetService<IMigrator>().MigrateAsync();
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO AssociationSettings (Id, Name, DefaultCulture, TimeZoneId, UpdatedAtUtc) VALUES (1, 'Entidad inventada', 'es', 'Europe/Madrid', '2026-01-01 00:00:00')");
        }

        SqliteConnection.ClearAllPools();

        using (var db = new AsociaDbContext(options))
        {
            var settings = await db.AssociationSettings.SingleAsync(s => s.Id == 1);
            Assert.Equal(EntityKind.Association, settings.EntityKind);
        }
    }
}
