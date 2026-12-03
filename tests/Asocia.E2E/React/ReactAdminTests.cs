using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El administrador anonimiza a un exsocio desde la ficha de React: marca el
// derecho de supresion y escribe el numero de socio. La ficha queda como
// «Exsocio nº X» y el historial dice quien lo hizo.
public sealed class ReactAdminTests : ReactTestHost
{
    private int _adminId;
    private int _memberId;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            var admin = ReactSeed.AddMember(
                db,
                1,
                "Ada",
                "Ministra",
                "admin@example.org",
                new DateOnly(2026, 1, 10),
                AppRole.Admin);
            var member = ReactSeed.AddMember(
                db,
                2,
                "Joan",
                "Vila Roca",
                "joan@example.org",
                new DateOnly(2026, 1, 10));
            member.LeftOn = new DateOnly(2027, 3, 1);
            member.LeaveReason = LeaveReason.Voluntary;
            db.SaveChanges();

            _adminId = admin.Id;
            _memberId = member.Id;
        });
    }

    [ReactFact]
    public async Task Admin_AnonymizesLeftMember_WritingTheNumber()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Admin_AnonymizesLeftMember_WritingTheNumber));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, _adminId, "Ada Ministra");
        await page.GotoAsync($"{BaseUrl}app/members/{_memberId}");
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" })
            .WaitForAsync();

        await page
            .GetByRole(
                AriaRole.Button,
                new PageGetByRoleOptions { Name = "Anonimizar datos personales" })
            .ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        await dialog.WaitForAsync();

        // Sin plazo de conservacion configurado hay que marcar que el
        // exsocio ha pedido el borrado.
        await dialog
            .GetByLabel("El exsocio ha pedido que se borren sus datos (derecho de supresión)")
            .CheckAsync();
        await dialog
            .GetByLabel("Escribe el número de socio (2) para confirmar")
            .FillAsync("2");
        await dialog
            .GetByRole(
                AriaRole.Button,
                new LocatorGetByRoleOptions { Name = "Anonimizar datos personales" })
            .ClickAsync();

        await Expect(page.GetByText("Exsocio nº 2").First).ToBeVisibleAsync();
        await Expect(page.GetByText("Anonimizado", new PageGetByTextOptions { Exact = true }).First)
            .ToBeVisibleAsync();
        await Expect(
            page.GetByText("Anonimizado a petición del exsocio por Ada Ministra", new PageGetByTextOptions { Exact = false }))
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
