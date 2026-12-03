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
    public async Task Get_ReturnsSuccess_WithSpanishByDefault()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();

        var response = await client.GetAsync("/Index");

        Assert.True(response.IsSuccessStatusCode, $"GET / devolvio {(int)response.StatusCode}");
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Te damos la bienvenida a Asocia", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Et donem la benvinguda", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_WithCatalanCookie_ReturnsCatalan()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/Index");
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");

        var response = await client.SendAsync(request);

        Assert.True(response.IsSuccessStatusCode, $"GET / devolvio {(int)response.StatusCode}");
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Et donem la benvinguda a Asocia", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Startup_CreatesDatabaseInWalMode_AndKeysFolder()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var response = await client.GetAsync("/Index");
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
