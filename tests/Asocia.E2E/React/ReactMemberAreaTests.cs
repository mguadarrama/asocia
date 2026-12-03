using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// Un socio sin rol de gestion: ve sus cuotas, no ve Socios ni Banco en el
// menu y, si escribe /app/members a mano, la guarda le lleva a «Sin permiso».
public sealed class ReactMemberAreaTests : ReactTestHost
{
    private const string MemberEmail = "laia@example.org";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            var member = ReactSeed.AddMember(
                db,
                1001,
                "Laia",
                "Ferrer Clos",
                MemberEmail,
                new DateOnly(2026, 12, 1));
            var feeType = ReactSeed.AddFeeType(db, "Cuota mensual inventada", 40);
            ReactSeed.AddPendingCharge(db, member, feeType, 40);
        });
    }

    [ReactFact]
    public async Task PlainMember_SeesOwnPendingFee_ButNotBoardScreens()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(PlainMember_SeesOwnPendingFee_ButNotBoardScreens));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, 1, "Laia Ferrer Clos");

        // Mis cuotas: la cuota pendiente sembrada con su periodo y estado.
        await page
            .GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Mis cuotas", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Mis cuotas" })
            .WaitForAsync();
        await Expect(page.GetByText("enero de 2027").First).ToBeVisibleAsync();
        await Expect(page.GetByText("Pendiente", new PageGetByTextOptions { Exact = true }).First)
            .ToBeVisibleAsync();

        // En el menu no hay Socios ni Banco para un socio sin rol.
        var menu = page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Menú" });
        await Expect(menu.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Socios" }))
            .ToHaveCountAsync(0);
        await Expect(menu.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Banco" }))
            .ToHaveCountAsync(0);

        // La guarda de ruta manda a «Sin permiso» aunque se escriba la URL.
        await page.GotoAsync($"{BaseUrl}app/members");
        await ReactLogin.WaitForPathAsync(page, "/app/forbidden");
        await Expect(page.GetByText("Sin permiso", new PageGetByTextOptions { Exact = true }))
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
