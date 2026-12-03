using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El mismo login con enlace magico a 390x844: el menu se abre como Sheet y la
// pagina no gana scroll horizontal (document.documentElement.scrollWidth).
public sealed class ReactMobileTests : ReactTestHost
{
    private const string MemberEmail = "laia@example.org";

    protected override bool RealAuthentication => true;

    protected override void Configure(KestrelFactory factory)
    {
        factory.Settings["Auth:PublicBaseUrl"] = "https://associacio.example";
        factory.Settings["Email:Smtp:Host"] = "smtp.example.org";
        factory.Settings["Email:FromAddress"] = "no-reply@example.org";
        factory.Settings["Email:PollSeconds"] = "1";
    }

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
                MemberEmail,
                new DateOnly(2026, 12, 1),
                AppRole.Treasurer);
        });
    }

    [ReactFact]
    public async Task MobileLogin_OpensSheetMenu_WithoutHorizontalScroll()
    {
        await using var context = await Browser.NewContextAsync(
            new BrowserNewContextOptions
            {
                ViewportSize = new ViewportSize { Width = 390, Height = 844 },
            });
        var page = await context.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            context,
            nameof(MobileLogin_OpensSheetMenu_WithoutHorizontalScroll));

        await ReactLogin.SignInWithMagicLinkAsync(
            page,
            BaseUrl,
            Factory,
            MemberEmail,
            "Laia Ferrer Clos");

        Assert.True(await ScrollWidthAsync(page) <= 390, "Inicio tiene scroll horizontal a 390 px.");

        // El menu de escritorio esta oculto: se abre el Sheet con el boton.
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Menú" }).ClickAsync();
        var sheet = page.GetByRole(AriaRole.Dialog);
        await Expect(sheet).ToBeVisibleAsync();
        await Expect(sheet.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Mis cuotas", Exact = true }))
            .ToBeVisibleAsync();
        await Expect(sheet.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Cuotas", Exact = true }))
            .ToBeVisibleAsync();

        Assert.True(await ScrollWidthAsync(page) <= 390, "El Sheet tiene scroll horizontal a 390 px.");

        trace.MarkPassed();
    }

    private static Task<int> ScrollWidthAsync(IPage page) =>
        page.EvaluateAsync<int>("() => document.documentElement.scrollWidth");
}
