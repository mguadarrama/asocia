using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// Tesoreria en la app de React: revisar un ingreso que coincide con una cuota
// y dejarla pagada. El recorrido de caja queda pendiente de la tarea 234
// (pantalla de Caja en React), que es la que permite cobrar en efectivo.
public sealed class ReactTreasurerTests : ReactTestHost
{
    private int _treasurerId;
    private int _chargeId;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            var treasurer = ReactSeed.AddMember(
                db,
                99,
                "Joana",
                "Tresorera Exemple",
                "tresorera@example.org",
                new DateOnly(2026, 12, 1),
                AppRole.Treasurer);
            var marta = ReactSeed.AddMember(
                db,
                5,
                "Marta",
                "Puig Soler",
                "marta@example.org",
                new DateOnly(2026, 12, 1));
            var feeType = ReactSeed.AddFeeType(db, "Cuota mensual inventada", 40);
            var charge = ReactSeed.AddPendingCharge(db, marta, feeType, 40);

            var account = ReactSeed.AddBankAccount(db, "Cuenta inventada");
            ReactSeed.AddIncome(db, account, new DateOnly(2027, 1, 15), 40, "MARTA PUIG SOLER");

            _treasurerId = treasurer.Id;
            _chargeId = charge.Id;
        });
    }

    [ReactFact]
    public async Task Treasurer_ConfirmsMatchingIncome_AndChargeBecomesPaid()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Treasurer_ConfirmsMatchingIncome_AndChargeBecomesPaid));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, _treasurerId, "Joana Tresorera Exemple");

        // Menu -> Banco -> Revisar ingresos.
        await page
            .GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Banco", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Movimientos bancarios" })
            .WaitForAsync();
        await page
            .GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Secciones de banco" })
            .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Revisar ingresos", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Revisar ingresos" })
            .WaitForAsync();

        var row = page
            .Locator("[data-slot='card']", new PageLocatorOptions { HasText = "Marta Puig Soler" })
            .First;
        await Expect(row.GetByText("Marta Puig Soler (5)")).ToBeVisibleAsync();

        // El ingreso coincide con la cuota de enero: se confirma la sugerencia.
        await row
            .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirmar", Exact = true })
            .ClickAsync();

        // La fila cambia de estado a resuelta y permite deshacer.
        await Expect(
            row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Deshacer" }))
            .ToBeVisibleAsync();
        await Expect(row.GetByText("Asignado a Marta Puig Soler", new LocatorGetByTextOptions { Exact = false }))
            .ToBeVisibleAsync();

        // Y la cuota queda pagada en su ficha.
        await page.GotoAsync($"{BaseUrl}app/fees/charges/{_chargeId}");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cuota" })
            .WaitForAsync();
        await Expect(page.GetByText("Pagada", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();

        trace.MarkPassed();
    }

    // La Caja de React es la tarea 234 y aun no existe. Cobrar una cuota en
    // efectivo solo se puede hacer hoy desde /Ledger/Cash (Razor), asi que el
    // recorrido no se escribe contra una pantalla que no es la de esta tarea.
    [Fact(Skip = "pendiente: la pantalla de Caja en React es la tarea 234")]
    public void Treasurer_CollectsFeeInCash_AndBalanceChanges()
    {
    }
}
