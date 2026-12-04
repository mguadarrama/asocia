using Asocia.Tests.Support;

namespace Asocia.Tests.Smoke;

// Dos factories a la vez no se pisan: cada una usa su propia carpeta.
public sealed class FactoryIsolationTests : IDisposable
{
    private readonly TempDataPath _first = new();
    private readonly TempDataPath _second = new();

    public void Dispose()
    {
        _first.Dispose();
        _second.Dispose();
    }

    [Fact]
    public async Task TwoFactories_CreateSeparateDatabases()
    {
        using var first = new AsociaWebFactory(_first.Path);
        using var second = new AsociaWebFactory(_second.Path);

        var firstResponse = await first.CreateClient().GetAsync("/health");
        var secondResponse = await second.CreateClient().GetAsync("/health");

        Assert.True(firstResponse.IsSuccessStatusCode, "la primera app arranca");
        Assert.True(secondResponse.IsSuccessStatusCode, "la segunda app arranca");

        var firstDb = Path.Combine(_first.Path, "app.db");
        var secondDb = Path.Combine(_second.Path, "app.db");
        Assert.True(File.Exists(firstDb), "la primera app crea su app.db");
        Assert.True(File.Exists(secondDb), "la segunda app crea su app.db");
        Assert.True(Directory.Exists(Path.Combine(_first.Path, "keys")), "la primera app crea su keys");
        Assert.True(Directory.Exists(Path.Combine(_second.Path, "keys")), "la segunda app crea su keys");
    }
}
