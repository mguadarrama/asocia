using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Persistence;

public sealed class InitialMigrationTests : IDisposable
{
    private static readonly string[] Tables =
    [
        "AssociationSettings",
        "Members",
        "MemberRoles",
        "MemberPayerAliases",
        "MemberHistoryEntries",
        "MagicLinkTokens",
        "OutboxMessages",
        "FeeTypes",
        "FeeCharges",
        "FeePayments",
        "BankAccounts",
        "BankStatementImports",
        "BankTransactions",
    ];

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Migration_Applies_ToEmptyDatabase_AndModelIsCurrent()
    {
        var options = new DbContextOptionsBuilder<AsociaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_data.Path, "app.db")}")
            .Options;

        using var db = new AsociaDbContext(options);
        var initializer = new DatabaseInitializer(
            Options.Create(new AsociaOptions { DataPath = _data.Path }),
            TimeProvider.System);

        await initializer.InitializeAsync(db);

        foreach (var table in Tables)
        {
            Assert.True(await TableExistsAsync(table), $"la tabla {table} existe");
        }

        Assert.False(db.Database.HasPendingModelChanges(), "el modelo no tiene cambios pendientes");
    }

    private async Task<bool> TableExistsAsync(string table)
    {
        using var connection = new SqliteConnection($"Data Source={Path.Combine(_data.Path, "app.db")}");
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $table;";
        command.Parameters.AddWithValue("$table", table);
        return (long?)await command.ExecuteScalarAsync() == 1;
    }
}
