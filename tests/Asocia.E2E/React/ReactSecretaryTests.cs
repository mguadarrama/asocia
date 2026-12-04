using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// El secretario da de alta un socio en la app de React, lo busca en la lista,
// abre su ficha y lo da de baja con su motivo.
public sealed class ReactSecretaryTests : ReactTestHost
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        Seed(db =>
        {
            ReactSeed.AddMember(
                db,
                1,
                "Joana",
                "Secretaria Exemple",
                "secretaria@example.org",
                new DateOnly(2026, 1, 10),
                AppRole.Secretary);
        });
    }

    [ReactFact]
    public async Task Secretary_CreatesSearchesOpensAndLeavesMember()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Secretary_CreatesSearchesOpensAndLeavesMember));

        await ReactLogin.OpenAppAsAsync(page, BaseUrl, 1, "Joana Secretaria Exemple");

        await page
            .GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Menú" })
            .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Registro de socios", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Socios" })
            .WaitForAsync();
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Nueva alta" }).ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Alta de socio" })
            .WaitForAsync();

        // El numero propuesto llega del formulario y no se toca.
        var memberNumber = page.GetByLabel(
            "Número de socio",
            new PageGetByLabelOptions { Exact = true });
        await Expect(memberNumber).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("^[0-9]+$"));
        var proposed = await memberNumber.InputValueAsync();
        Assert.False(string.IsNullOrWhiteSpace(proposed));

        await page.GetByLabel("Nombre", new PageGetByLabelOptions { Exact = true }).FillAsync("Jordi");
        await page
            .GetByLabel("Apellidos", new PageGetByLabelOptions { Exact = true })
            .FillAsync("Vila Roca");
        await page
            .GetByLabel("Correo electrónico", new PageGetByLabelOptions { Exact = true })
            .FillAsync("jordi@example.org");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" })
            .WaitForAsync();
        await Expect(
            page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Jordi Vila Roca" }))
            .ToBeVisibleAsync();

        // Busqueda en la lista por nombre.
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Volver a la lista" }).First.ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Socios" })
            .WaitForAsync();
        await page.GetByLabel("Buscar", new PageGetByLabelOptions { Exact = true }).FillAsync("Jordi");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Buscar" }).ClickAsync();
        await page.WaitForFunctionAsync(
            "() => window.location.pathname === '/app/members' && window.location.search.includes('search=Jordi')");

        // La ficha se abre desde el nombre de la fila.
        await page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Jordi Vila Roca" }).ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Ficha del socio" })
            .WaitForAsync();

        // Baja con motivo: el dialogo pide fecha (ya propuesta) y motivo.
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Dar de baja" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog).WaitForAsync();
        await page
            .GetByLabel("Motivo de la baja", new PageGetByLabelOptions { Exact = true })
            .SelectOptionAsync("Voluntary");

        var confirm = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Confirmar baja" });
        await Expect(confirm).ToBeEnabledAsync();
        await confirm.ClickAsync();

        // El aviso se ve aunque la ficha refrescada desmonte el diálogo: el
        // onSuccess del propio useMutation lo lanza antes de invalidar.
        await Expect(
            page.GetByText("Baja registrada.", new PageGetByTextOptions { Exact = true }))
            .ToBeVisibleAsync();
        await Expect(page.GetByText("De baja desde el", new PageGetByTextOptions { Exact = false }))
            .ToBeVisibleAsync();

        // Y sigue de baja al volver a la lista con el filtro «De baja».
        await page.GotoAsync($"{BaseUrl}app/members?status=left");
        await Expect(page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Jordi Vila Roca" }))
            .ToBeVisibleAsync();

        trace.MarkPassed();
    }
}
