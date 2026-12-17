using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Persistence;

// La migración AddReceipts crea la tabla Receipts con el número único y
// el índice único (año, secuencia), que garantizan que un número nunca
// se reutiliza.
public sealed class ReceiptMigrationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Migration_CreatesReceiptsTableWithUniqueNumberAndSequence()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        using (var db = new AsociaDbContext(options))
        {
            var initializer = new DatabaseInitializer(
                Options.Create(new AsociaOptions { DataPath = _data.Path }),
                TimeProvider.System);
            await initializer.InitializeAsync(db);
        }

        using var connection = new SqliteConnection(
            $"Data Source={Path.Combine(_data.Path, "app.db")}");
        await connection.OpenAsync();

        var columns = await ReadNamesAsync(connection, "PRAGMA table_info(Receipts);");
        Assert.Contains("Number", columns);
        Assert.Contains("Year", columns);
        Assert.Contains("Sequence", columns);
        Assert.Contains("FeeChargeId", columns);
        Assert.Contains("MemberId", columns);
        Assert.Contains("Status", columns);
        Assert.Contains("IssuedAtUtc", columns);
        Assert.Contains("CancelledAtUtc", columns);
        Assert.Contains("CancelReason", columns);
        Assert.Contains("IsManualCancellation", columns);
        Assert.Contains("BlocksAutoReissue", columns);
        // Sin columnas duplicadas por las navegaciones sin configurar.
        Assert.DoesNotContain(columns, c => c.EndsWith("1", StringComparison.Ordinal));
        Assert.DoesNotContain("FeeChargeId1", columns);
        Assert.DoesNotContain("MemberId1", columns);
        Assert.Contains("EntityName", columns);
        Assert.Contains("MemberName", columns);
        Assert.Contains("PaymentsDetail", columns);
        Assert.Contains("Culture", columns);

        var foreignKeys = await ReadForeignKeysAsync(connection);
        Assert.Contains("FeeCharges", foreignKeys);
        Assert.Contains("Members", foreignKeys);

        var indexes = await ReadIndexesAsync(connection);
        Assert.Contains(indexes, i => i.StartsWith("IX_Receipts_Number|", StringComparison.Ordinal)
            && i.Contains("UNIQUE", StringComparison.Ordinal));
        Assert.Contains(indexes, i => i.Contains("Year", StringComparison.Ordinal)
            && i.Contains("Sequence", StringComparison.Ordinal)
            && i.Contains("UNIQUE", StringComparison.Ordinal));
        // Un solo recibo emitido por cuota, garantizado por la base de datos.
        Assert.Contains(indexes, i => i.StartsWith("IX_Receipts_FeeChargeId|", StringComparison.Ordinal)
            && i.Contains("UNIQUE", StringComparison.Ordinal)
            && i.Contains("Status = 'Issued'", StringComparison.Ordinal));
    }

    private static async Task<List<string>> ReadNamesAsync(
        SqliteConnection connection, string sql)
    {
        var names = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(1));
        }

        return names;
    }

    private static async Task<List<string>> ReadForeignKeysAsync(SqliteConnection connection)
    {
        var tables = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_key_list(Receipts);";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(2));
        }

        return tables;
    }

    private static async Task<List<string>> ReadIndexesAsync(SqliteConnection connection)
    {
        var names = new List<string>();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT name || '|' || COALESCE(sql, '') FROM sqlite_master
            WHERE type = 'index' AND tbl_name = 'Receipts';
            """;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
