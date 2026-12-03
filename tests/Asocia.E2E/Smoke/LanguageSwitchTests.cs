using Asocia.E2E.Support;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Smoke;

public sealed class LanguageSwitchTests(ITestOutputHelper output) : IAsyncLifetime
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

        var probe = await starter.GetAsync("/");
        output.WriteLine($"probe via starter client: {(int)probe.StatusCode}");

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
    public async Task SwitchingLanguage_ChangesText_AndPersistsOnReload()
    {
        var page = await _browser!.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(SwitchingLanguage_ChangesText_AndPersistsOnReload));
        await page.GotoAsync(_baseUrl + "Index");

        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Te damos la bienvenida a Asocia" })
            .WaitForAsync();

        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Catalán" })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Et donem la benvinguda a Asocia" })
            .WaitForAsync();

        await page.ReloadAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Et donem la benvinguda a Asocia" })
            .WaitForAsync();

        trace.MarkPassed();
    }
}
