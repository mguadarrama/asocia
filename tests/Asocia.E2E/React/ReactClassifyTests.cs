using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El tesorero clasifica un gasto del banco desde React con una categoria
// existente y el movimiento deja de estar pendiente.
public sealed class ReactClassifyTests : ReactTestHost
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
            ReactSeed.AddCategory(db, "Gastos bancarios");
            var account = ReactSeed.AddBankAccount(db, "Cuenta inventada");
            ReactSeed.AddExpense(
                db,
                account,
                new DateOnly(2027, 1, 15),
                50,
                "ASSEGURANÇA LOCAL");

            _treasurerId = treasurer.Id;
        });
    }

    [ReactFact]
    public async Task Treasurer_ClassifiesExpense_AndItLeavesTheQueue()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Treasurer_ClassifiesExpense_AndItLeavesTheQueue));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, _treasurerId, "Joana Tresorera Exemple");
        await page.GotoAsync($"{BaseUrl}app/ledger/classify");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Clasificar movimientos" })
            .WaitForAsync();

        var card = page
            .Locator("[data-slot='card']", new PageLocatorOptions { HasText = "ASSEGURANÇA LOCAL" })
            .First;
        await card.Locator("select").SelectOptionAsync(
            new SelectOptionValue { Label = "Gastos bancarios" });
        await card
            .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Clasificar", Exact = true })
            .ClickAsync();

        await Expect(
            page.GetByText("Clasificado como Gastos bancarios", new PageGetByTextOptions { Exact = true }))
            .ToBeVisibleAsync();

        await page.GotoAsync($"{BaseUrl}app/ledger/movements?year=2027");
        await Expect(
            page.GetByRole(AriaRole.Cell, new PageGetByRoleOptions { Name = "Gastos bancarios", Exact = true }).First)
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
