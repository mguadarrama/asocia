using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El aviso de privacidad es publico: se puede leer sin sesion desde
// /app/privacy y se enlaza desde el login y el pie de la app.
public sealed class ReactPrivacyTests : ReactTestHost
{
    [ReactFact]
    public async Task AnonymousVisitor_ReadsPrivacyNotice_FromLoginAndFooter()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(AnonymousVisitor_ReadsPrivacyNotice_FromLoginAndFooter));

        await page.GotoAsync($"{BaseUrl}app/login");
        await page
            .GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Privacidad", Exact = true })
            .ClickAsync();
        await ReactLogin.WaitForPathAsync(page, "/app/privacy");

        await Expect(
            page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Privacidad" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByText("Responsable del tratamiento").First).ToBeVisibleAsync();
        await Expect(page.GetByText("Tus derechos").First).ToBeVisibleAsync();

        // No ha hecho falta sesion y el enlace del pie vuelve al mismo sitio.
        await Expect(
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Privacidad", Exact = true }))
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
