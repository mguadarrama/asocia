using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Asocia.Tests.TestMigrations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Persistence;

public sealed class DatabaseInitializerTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose()
    {
        _data.Dispose();
    }

    private DatabaseInitializer CreateInitializer() => new(
        Options.Create(new AsociaOptions { DataPath = _data.Path }),
        TimeProvider.System);

    private TestDbContext CreateDb() => new(
        new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(
                $"Data Source={Path.Combine(_data.Path, "app.db")}",
                options => options.MigrationsAssembly(typeof(TestDbContext).Assembly.GetName().Name))
            .Options);

    private static async Task<string> JournalModeAsync(string dbFile)
    {
        using var connection = new SqliteConnection($"Data Source={dbFile}");
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";
        return (string?)await command.ExecuteScalarAsync() ?? "";
    }

    private static async Task<bool> TableExistsAsync(string dbFile, string table)
    {
        using var connection = new SqliteConnection($"Data Source={dbFile}");
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $table;";
        command.Parameters.AddWithValue("$table", table);
        return (long?)await command.ExecuteScalarAsync() == 1;
    }

    [Fact]
    public async Task FreshDatabase_MigratesWithoutBackup()
    {
        using var db = CreateDb();

        await CreateInitializer().InitializeAsync(db);

        var dbFile = Path.Combine(_data.Path, "app.db");
        Assert.True(File.Exists(dbFile), "se crea la base de datos");
        Assert.Equal("wal", await JournalModeAsync(dbFile));
        Assert.True(await TableExistsAsync(dbFile, "SmokeItems"), "se aplica la migracion");
        Assert.Empty(Directory.GetFiles(Path.Combine(_data.Path, "backups")));
    }

    [Fact]
    public async Task ExistingDatabaseWithPendingMigration_CreatesBackupBeforeMigrating()
    {
        var dbFile = Path.Combine(_data.Path, "app.db");
        await File.WriteAllBytesAsync(dbFile, []);
        using var db = CreateDb();

        await CreateInitializer().InitializeAsync(db);

        var backups = Directory.GetFiles(Path.Combine(_data.Path, "backups"));
        var backup = Assert.Single(backups);
        Assert.Matches(@"app-.*-\d{8}-\d{6}\.db$", backup);
        var header = new byte[16];
        using (var stream = File.OpenRead(backup))
        {
            Assert.Equal(16, await stream.ReadAsync(header.AsMemory()));
        }
        Assert.Equal("SQLite format 3\0", System.Text.Encoding.ASCII.GetString(header));
        Assert.True(await TableExistsAsync(dbFile, "SmokeItems"), "se aplica la migracion tras la copia");
    }

    [Fact]
    public async Task UpToDateDatabase_CreatesNoBackup()
    {
        using (var db = CreateDb())
        {
            await CreateInitializer().InitializeAsync(db);
        }

        using (var db = CreateDb())
        {
            await CreateInitializer().InitializeAsync(db);
        }

        Assert.Empty(Directory.GetFiles(Path.Combine(_data.Path, "backups")));
    }
}
