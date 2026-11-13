using Asocia.E2E.Support;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.Auth;

// Tarea 034: el enlace de una invitación (/Auth/Login?email=...) redirige a
// una URL limpia y deja el formulario con el email ya escrito.
public sealed class LoginPrefillTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString() ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();

        var dataPath = _factory?.DataPath;
        _factory?.Dispose();

        if (dataPath is not null)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataPath, recursive: true);
        }
    }

    [Fact]
    public async Task Login_WithEmailParam_PrefillsForm_WithoutLeavingEmailInUrl()
    {
        var page = await _browser!.NewPageAsync();
        await page.GotoAsync($"{_baseUrl}Auth/Login?email=nova%40example.org");

        await Expect(page.GetByLabel("Email")).ToHaveValueAsync("nova@example.org");
        Assert.DoesNotContain("email=", page.Url, StringComparison.Ordinal);
    }
}
