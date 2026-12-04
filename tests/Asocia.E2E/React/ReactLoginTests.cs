using System.Collections.Concurrent;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Asocia.E2E.React;

// Recorrido completo de sesion contra la app de React de verdad: el enlace
// magico, el token fuera de la URL, Inicio con el nombre y la salida. Incluye
// el cambio de nombre de la asociacion como admin para comprobar que el token
// antiforgery se renueva al cambiar de identidad (el primer POST despues del
// login usa el token anonimo cacheado y el cliente lo repite tras csrf.invalid).
public sealed class ReactLoginTests : ReactTestHost
{
    private const string AdminEmail = "aina@example.org";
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
                new DateOnly(2027, 1, 10));
            ReactSeed.AddMember(
                db,
                1,
                "Aina",
                "Administradora Exemple",
                AdminEmail,
                new DateOnly(2026, 1, 10),
                AppRole.Admin);
        });
    }

    [ReactFact]
    public async Task Member_SignsIn_WithMagicLink_AndSignsOut()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Member_SignsIn_WithMagicLink_AndSignsOut));

        var logoutStatuses = new ConcurrentQueue<int>();
        page.Response += (_, response) =>
        {
            if (string.Equals(response.Request.Method, "POST", StringComparison.Ordinal)
                && response.Url.EndsWith("/api/v1/auth/logout", StringComparison.Ordinal))
            {
                logoutStatuses.Enqueue(response.Status);
            }
        };

        await ReactLogin.SignInWithMagicLinkAsync(
            page,
            BaseUrl,
            Factory,
            MemberEmail,
            "Laia Ferrer Clos");

        // El enlace ha llevado a la portada de la app y el nombre sale en Inicio.
        Assert.Equal($"{BaseUrl}app", page.Url.TrimEnd('/'));
        await Expect(
            page.GetByRole(
                AriaRole.Heading,
                new PageGetByRoleOptions { Name = "Hola, Laia Ferrer Clos" }))
            .ToBeVisibleAsync();

        // Salir es un POST despues del login: el cliente manda el token
        // cacheado de antes de entrar, el servidor lo rechaza y el middleware
        // pide uno nuevo y repite la peticion.
        await page
            .GetByRole(
                AriaRole.Button,
                new PageGetByRoleOptions { Name = "Laia Ferrer Clos", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Menuitem, new PageGetByRoleOptions { Name = "Salir", Exact = true })
            .ClickAsync();
        await ReactLogin.WaitForPathAsync(page, "/app/login");
        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Enviar el enlace" })
            .WaitForAsync();
        var logout = logoutStatuses.ToArray();
        Assert.Contains(400, logout);
        Assert.Equal(204, logout[^1]);
        Assert.Contains("/app/login", page.Url, StringComparison.Ordinal);

        // Sin sesion, una ruta protegida vuelve al login con la ruta de vuelta.
        await page.GotoAsync($"{BaseUrl}app/members");
        await ReactLogin.WaitForPathAsync(page, "/app/login");
        Assert.Contains("returnTo=", page.Url, StringComparison.Ordinal);

        trace.MarkPassed();
    }

    [ReactFact]
    public async Task Admin_ChangesAssociationName_AndCsrfTokenRenewsAfterIdentityChange()
    {
        var page = await Browser.NewPageAsync();
        await using var trace = await PlaywrightTrace.StartAsync(
            page.Context,
            nameof(Admin_ChangesAssociationName_AndCsrfTokenRenewsAfterIdentityChange));

        var csrfRequests = new ConcurrentQueue<string>();
        var settingsPutStatuses = new ConcurrentQueue<int>();

        page.Request += (_, request) =>
        {
            if (request.Url.Contains("/api/v1/auth/csrf", StringComparison.Ordinal))
            {
                csrfRequests.Enqueue(request.Url);
            }
        };
        page.Response += (_, response) =>
        {
            if (string.Equals(response.Request.Method, "PUT", StringComparison.Ordinal)
                && response.Url.Contains("/api/v1/settings", StringComparison.Ordinal)
                && !response.Url.Contains("/api/v1/settings/", StringComparison.Ordinal))
            {
                settingsPutStatuses.Enqueue(response.Status);
            }
        };

        await ReactLogin.SignInWithMagicLinkAsync(
            page,
            BaseUrl,
            Factory,
            AdminEmail,
            "Aina Administradora Exemple");

        await page
            .GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Menú" })
            .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Ajustes", Exact = true })
            .ClickAsync();
        await page
            .GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Configuración de la asociación" })
            .WaitForAsync();

        await page.GetByLabel("Nombre", new PageGetByLabelOptions { Exact = true }).FillAsync(
            "Associació Inventada");
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Guardar" }).ClickAsync();

        await page.GetByText("Configuración guardada.").WaitForAsync();

        // El nombre nuevo sale en la cabecera.
        await Expect(
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Associació Inventada" }))
            .ToBeVisibleAsync();

        // Cambiar de identidad invalida el token: el PUT se rechaza primero con
        // csrf.invalid (400) y el cliente pide otro token y lo repite (200).
        var statuses = settingsPutStatuses.ToArray();
        Assert.Contains(400, statuses);
        Assert.Equal(204, statuses[^1]);
        Assert.True(
            csrfRequests.Count >= 2,
            $"Se esperaban al menos dos peticiones de CSRF y hubo {csrfRequests.Count}.");

        trace.MarkPassed();
    }
}
