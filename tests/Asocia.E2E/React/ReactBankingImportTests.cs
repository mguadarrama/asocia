using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El tesorero sube el extracto inventado de CaixaBank desde React, ve el
// recuento y los movimientos en la lista.
public sealed class ReactBankingImportTests : ReactTestHost
{
    private int _treasurerId;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            var treasurer = ReactSeed.AddMember(
                db,
                1,
                "Joana",
                "Tresorera Exemple",
                "tresorera@example.org",
                new DateOnly(2026, 12, 1),
                AppRole.Treasurer);
            _treasurerId = treasurer.Id;
        });
    }

    [ReactFact]
    public async Task Treasurer_UploadsStatement_SeesCounts_AndMovementsInList()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Treasurer_UploadsStatement_SeesCounts_AndMovementsInList));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, _treasurerId, "Joana Tresorera Exemple");
        await page.GotoAsync($"{BaseUrl}app/banking/import");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Importar extracto" })
            .WaitForAsync();

        await page
            .GetByLabel("Fichero", new PageGetByLabelOptions { Exact = true })
            .SetInputFilesAsync(ReactSeed.FixturePath("caixabank-sample.xls"));
        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Importar", Exact = true })
            .ClickAsync();

        await Expect(page.GetByText("15 nuevos, 0 duplicados.", new PageGetByTextOptions { Exact = true }))
            .ToBeVisibleAsync();

        await page.GotoAsync($"{BaseUrl}app/banking");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Movimientos bancarios" })
            .WaitForAsync();
        await Expect(page.GetByText("QUOTA 2027 SOCI 112", new PageGetByTextOptions { Exact = false }).First)
            .ToBeVisibleAsync();
        await Expect(page.GetByText("ASSEGURANÇA LOCAL", new PageGetByTextOptions { Exact = false }).First)
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
