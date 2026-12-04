using Asocia.Tests.Support;
using Microsoft.Data.Sqlite;

namespace Asocia.Tests.Smoke;

public sealed class HomePageTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose()
    {
        _data.Dispose();
    }

    [Fact]
    public async Task Startup_CreatesDatabaseInWalMode_AndKeysFolder()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var response = await client.GetAsync("/health");
        response.EnsureSuccessStatusCode();

        var dbFile = Path.Combine(_data.Path, "app.db");
        Assert.True(File.Exists(dbFile), "al arrancar se crea <DataPath>/app.db");
        Assert.True(Directory.Exists(Path.Combine(_data.Path, "keys")), "al arrancar se crea <DataPath>/keys");

        using var connection = new SqliteConnection($"Data Source={dbFile}");
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";
        var mode = (string?)await command.ExecuteScalarAsync();
        Assert.Equal("wal", mode);
    }
}
