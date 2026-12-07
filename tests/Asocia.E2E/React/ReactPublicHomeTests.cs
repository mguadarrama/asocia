using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// La portada pública vive en "/" y se ve sin sesión. «Acceso socios» lleva
// al login de la intranet (/app). Los datos son inventados.
public sealed class ReactPublicHomeTests : ReactTestHost
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            var settings = db.AssociationSettings.Find(1);
            if (settings is null)
            {
                settings = new Asocia.Core.Settings.AssociationSettings { Id = 1 };
                db.AssociationSettings.Add(settings);
            }

            settings.Name = "Associació Inventada";
            settings.PublicHomeEnabled = true;
            settings.PublicPresentationEs = "Text de presentació inventat.";
            settings.PublicPresentationCa = "Text de presentació inventat en català.";
            settings.ContactEmail = "contacte@example.org";
            settings.PublicPhone = "600000000";
            settings.UpdatedAtUtc = ReactSeed.Now;
            db.SaveChanges();
        });
    }

    [ReactFact]
    public async Task AnonymousVisitor_SeesPublicHome_AndReachesLogin()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(AnonymousVisitor_SeesPublicHome_AndReachesLogin));

        await page.GotoAsync(BaseUrl);

        await Expect(
            page.GetByRole(
                AriaRole.Heading,
                new PageGetByRoleOptions { Name = "Associació Inventada" }))
            .ToBeVisibleAsync();
        await Expect(page.GetByText("Text de presentació inventat.")).ToBeVisibleAsync();

        // El email y el teléfono no están en la página (ni en el HTML) hasta
        // que alguien pulsa el botón: así no los recogen los robots de spam.
        await Expect(page.GetByText("contacte@example.org")).ToHaveCountAsync(0);
        await Expect(page.GetByText("600000000")).ToHaveCountAsync(0);

        await page
            .GetByRole(
                AriaRole.Button,
                new PageGetByRoleOptions { Name = "Mostrar email y teléfono" })
            .ClickAsync();

        var email = page.GetByRole(
            AriaRole.Link,
            new PageGetByRoleOptions { Name = "contacte@example.org" });
        await Expect(email).ToBeVisibleAsync();
        Assert.Equal("mailto:contacte@example.org", await email.GetAttributeAsync("href"));
        await Expect(
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "600000000" }))
            .ToBeVisibleAsync();

        await Expect(
            page.GetByRole(
                AriaRole.Link,
                new PageGetByRoleOptions { Name = "Acceso socios" }))
            .ToBeVisibleAsync();

        await page
            .GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Acceso socios" })
            .ClickAsync();

        await ReactLogin.WaitForPathAsync(page, "/app/login");
        await Expect(
            page.GetByRole(
                AriaRole.Button,
                new PageGetByRoleOptions { Name = "Enviar el enlace" }))
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
