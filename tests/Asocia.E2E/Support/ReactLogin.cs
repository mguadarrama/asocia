using System.Text.RegularExpressions;
using Asocia.Core.Email;
using Microsoft.Playwright;

namespace Asocia.E2E.Support;

// Ayudas de sesion para la app de React (/app). Dos caminos:
//  - el login real con enlace magico (email falso + /app/auth/verify), que
//    comprueba la cookie, el CSRF y el token fuera de la URL;
//  - el atajo con TestAuth (cabecera X-Test-Member), que entra como un socio
//    concreto sin pasar por el email y sirve para los recorridos por rol.
public static class ReactLogin
{
    public const string LoginPath = "/app/login";

    // Pide el enlace en /app/login, lee el token del FakeEmailTransport, abre
    // /app/auth/verify, pulsa «Entrar» y espera a Inicio con el nombre.
    // Devuelve el token usado (ya consumido).
    public static async Task<string> SignInWithMagicLinkAsync(
        IPage page,
        string baseUrl,
        KestrelFactory factory,
        string email,
        string expectedDisplayName,
        TimeSpan? emailTimeout = null)
    {
        await page.GotoAsync($"{baseUrl}app/login");
        await page.GetByLabel("Email", new PageGetByLabelOptions { Exact = true }).FillAsync(email);
        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Enviar el enlace" })
            .ClickAsync();
        await page.GetByText("Si este email está en el registro").WaitForAsync();

        var message = await WaitForEmailAsync(
            factory,
            email,
            emailTimeout ?? TimeSpan.FromSeconds(60));
        var token = ExtractToken(message.TextBody);

        await page.GotoAsync($"{baseUrl}app/auth/verify?token={Uri.EscapeDataString(token)}");

        // El token se borra de la barra de direcciones en cuanto React monta.
        await page.WaitForFunctionAsync(
            "() => !new URLSearchParams(window.location.search).has('token')",
            null,
            new PageWaitForFunctionOptions { Timeout = 15_000 });
        Assert.DoesNotContain("token=", page.Url, StringComparison.OrdinalIgnoreCase);

        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Entrar" })
            .ClickAsync();
        await WaitForHomeAsync(page, expectedDisplayName);
        return token;
    }

    // Atajo por rol: la cabecera X-Test-Member autentica cada peticion (tambien
    // las de fetch) y la app de React la ve como la sesion del socio. Hay que
    // llamarlo antes de navegar.
    public static async Task OpenAppAsAsync(
        IPage page,
        string baseUrl,
        int memberId,
        string expectedDisplayName)
    {
        await Login.LoginAsAsync(page, memberId);
        await page.GotoAsync($"{baseUrl}app");
        await WaitForHomeAsync(page, expectedDisplayName);
    }

    public static async Task WaitForHomeAsync(IPage page, string expectedDisplayName)
    {
        await page
            .GetByRole(
                AriaRole.Heading,
                new PageGetByRoleOptions { Name = $"Hola, {expectedDisplayName}" })
            .WaitForAsync();
    }

    public static async Task SignOutAsync(IPage page)
    {
        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Salir" })
            .ClickAsync();
        await WaitForPathAsync(page, "/app/login");
        await page
            .GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Enviar el enlace" })
            .WaitForAsync();
    }

    // React Router cambia la URL con history.replaceState: segun el momento,
    // WaitForURLAsync puede perder ese cambio porque no es una navegacion de
    // documento. Sondear location es estable para las rutas de la app.
    public static Task WaitForPathAsync(IPage page, string path) =>
        page.WaitForFunctionAsync(
            "() => window.location.pathname === '" + path + "'",
            null,
            new PageWaitForFunctionOptions { Timeout = 15_000 });

    public static async Task<EmailMessage> WaitForEmailAsync(
        KestrelFactory factory,
        string to,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var found = factory.Emails.Sent.FirstOrDefault(
                message => string.Equals(message.ToAddress, to, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
            {
                return found;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException(
            $"El email para {to} no ha llegado en {timeout.TotalSeconds} s.");
    }

    public static string ExtractToken(string body)
    {
        var match = Regex.Match(body, @"token=([A-Za-z0-9\-_]+)");
        Assert.True(match.Success, "El email no trae enlace con token.");
        return match.Groups[1].Value;
    }
}
