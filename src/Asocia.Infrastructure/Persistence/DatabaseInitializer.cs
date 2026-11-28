using System.Globalization;
using System.Reflection;
using Asocia.Core.Settings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Persistence;

// Aplica las migraciones pendientes al arrancar. Antes de migrar una base de
// datos que ya existe, guarda una copia con VACUUM INTO (seguro con WAL).
// Usa ADO.NET directamente porque VACUUM INTO no acepta parametros.
public sealed class DatabaseInitializer(IOptions<AsociaOptions> options, TimeProvider timeProvider)
{
    public async Task InitializeAsync(DbContext db, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(db);

        var dataPath = options.Value.DataPath;
        var appVersion = Assembly
            .GetEntryAssembly()
            ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

        Directory.CreateDirectory(dataPath);
        var backupsDir = Path.Combine(dataPath, "backups");
        Directory.CreateDirectory(backupsDir);

        var dbFile = Path.Combine(dataPath, "app.db");
        var alreadyExisted = File.Exists(dbFile);
        var connectionString = $"Data Source={dbFile}";

        // Activa WAL y crea el fichero si es la primera vez.
        using (var connection = new SqliteConnection(connectionString))
        {
            await connection.OpenAsync(cancellationToken);
            using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA journal_mode=WAL;";
            await pragma.ExecuteNonQueryAsync(cancellationToken);
        }

        var pending = await db.Database.GetPendingMigrationsAsync(cancellationToken);
        if (alreadyExisted && pending.Any())
        {
            var stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var safeVersion = string.Join("-", appVersion.Split(Path.GetInvalidFileNameChars()));
            var backup = Path.Combine(backupsDir, $"app-{safeVersion}-{stamp}.db");
            var escaped = backup.Replace("'", "''", StringComparison.Ordinal);
            using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            using var vacuum = connection.CreateCommand();
            vacuum.CommandText = $"VACUUM INTO '{escaped}';";
            await vacuum.ExecuteNonQueryAsync(cancellationToken);
        }

        await db.Database.MigrateAsync(cancellationToken);
    }
}
