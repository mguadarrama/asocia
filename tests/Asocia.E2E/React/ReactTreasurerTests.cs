using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// Tesoreria en la app de React: revisar un ingreso que coincide con una cuota
// y dejarla pagada, y cobrar una cuota mensual en efectivo desde la Caja.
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

            // Caja con saldo inicial para cobrar una cuota en efectivo. La
            // cuota mensual es de la tesorera: el socio de Marta ya tiene una
            // cuota manual y no conviene mezclar los dos casos.
            treasurer.RecurringFeeTypeId = feeType.Id;
            db.CashAccounts.Add(new CashAccount
            {
                Name = "Caja inventada",
                OpeningBalance = 100,
                OpeningDate = new DateOnly(2026, 12, 1),
                IsActive = true,
            });
            db.SaveChanges();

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

        // Menu -> Tesoreria -> Banco -> Revisar ingresos.
        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Tesorería", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "Banco", Exact = true })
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

    // La pantalla de Caja de React (tarea 234) cobra una cuota mensual en
    // efectivo y el saldo de la caja sube.
    [ReactFact]
    public async Task Treasurer_CollectsFeeInCash_AndBalanceChanges()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Treasurer_CollectsFeeInCash_AndBalanceChanges));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, _treasurerId, "Joana Tresorera Exemple");

        await page.GotoAsync($"{BaseUrl}app/ledger/cash");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Caja", Exact = true })
            .WaitForAsync();

        var balance = page
            .Locator("[data-slot='card']", new PageLocatorOptions { HasText = "Saldo actual" })
            .First;
        await Expect(balance).ToContainTextAsync("100,00");

        // Cobro de cuota en efectivo: el buscador propone el primer mes
        // pendiente y el importe de la cuota.
        await page
            .GetByRole(
                AriaRole.Button,
                new PageGetByRoleOptions { Name = "Cobro de cuota en efectivo" })
            .ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        await dialog.WaitForAsync();
        await dialog
            .GetByLabel("Buscar socio", new LocatorGetByLabelOptions { Exact = true })
            .FillAsync("Joana");
        await dialog
            .GetByRole(
                AriaRole.Button,
                new LocatorGetByRoleOptions { Name = "Buscar socio", Exact = true })
            .ClickAsync();

        await Expect(dialog.GetByText("Joana Tresorera Exemple (99)")).ToBeVisibleAsync();
        await dialog
            .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Registrar cobro" })
            .ClickAsync();

        await Expect(
            page.GetByText("Cobro registrado.", new PageGetByTextOptions { Exact = true }))
            .ToBeVisibleAsync();

        // 100 de saldo inicial + 40 de la cuota cobrada.
        await Expect(balance).ToContainTextAsync("140,00");

        trace.MarkPassed();
    }
}
