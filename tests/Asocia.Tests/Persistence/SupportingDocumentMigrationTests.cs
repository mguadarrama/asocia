using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Persistence;

// La migracion AddSupportingDocuments crea la tabla con sus columnas, las
// claves ajenas al banco y a la caja y la restriccion de un solo destino.
public sealed class SupportingDocumentMigrationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Migration_CreatesTableWithOneTargetConstraintAndForeignKeys()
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

        var columns = await ReadNamesAsync(connection, "PRAGMA table_info(SupportingDocuments);");
        Assert.Contains("OriginalFileName", columns);
        Assert.Contains("ContentType", columns);
        Assert.Contains("SizeBytes", columns);
        Assert.Contains("StoredFileName", columns);
        Assert.Contains("UploadedAtUtc", columns);
        Assert.Contains("UploadedByMemberId", columns);
        Assert.Contains("Source", columns);
        Assert.Contains("SenderEmail", columns);
        Assert.Contains("Notes", columns);
        Assert.Contains("Amount", columns);
        Assert.Contains("Date", columns);
        Assert.Contains("BankTransactionId", columns);
        Assert.Contains("CashEntryId", columns);

        var foreignKeys = await ReadForeignKeysAsync(connection);
        Assert.Contains("BankTransactions", foreignKeys);
        Assert.Contains("CashEntries", foreignKeys);
        Assert.Contains("Members", foreignKeys);

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT sql FROM sqlite_master WHERE type = 'table' AND name = 'SupportingDocuments';";
        var sql = (string?)await command.ExecuteScalarAsync();
        Assert.NotNull(sql);
        Assert.Contains("CK_SupportingDocuments_OneTarget", sql, StringComparison.Ordinal);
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
        command.CommandText = "PRAGMA foreign_key_list(SupportingDocuments);";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(2));
        }

        return tables;
    }
}
