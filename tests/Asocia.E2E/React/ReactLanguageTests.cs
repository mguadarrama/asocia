using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El selector de idioma de la cabecera cambia la app entera al catalan y
// guarda la preferencia; el <html lang> tambien cambia.
public sealed class ReactLanguageTests : ReactTestHost
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            ReactSeed.AddMember(
                db,
                1001,
                "Laia",
                "Ferrer Clos",
                "laia@example.org",
                new DateOnly(2026, 12, 1));
        });
    }

    [ReactFact]
    public async Task LanguageSwitcher_ChangesKnownTextsToCatalan()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(LanguageSwitcher_ChangesKnownTextsToCatalan));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, 1, "Laia Ferrer Clos");

        // El idioma vive en el menú del usuario, abajo en la columna lateral.
        await page
            .GetByRole(
                AriaRole.Button,
                new PageGetByRoleOptions { Name = "Laia Ferrer Clos", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Menuitemradio, new PageGetByRoleOptions { Name = "Catalán" })
            .ClickAsync();

        // Textos conocidos en catalan: menu e inicio.
        await Expect(page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Inici" }))
            .ToBeVisibleAsync();
        await Expect(
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Les meves quotes", Exact = true }))
            .ToBeVisibleAsync();

        var lang = await page.Locator("html").GetAttributeAsync("lang");
        Assert.Equal("ca", lang);

        // La preferencia queda guardada para la proxima visita.
        var stored = await page.EvaluateAsync<string?>(
            "() => window.localStorage.getItem('asocia.language')");
        Assert.Equal("ca", stored);

        trace.MarkPassed();
    }
}
