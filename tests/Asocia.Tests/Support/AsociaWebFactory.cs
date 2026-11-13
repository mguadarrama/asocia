using Asocia.Core.Email;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Support;

// Fabrica de la app para los tests: cada test usa su propia carpeta temporal
// como DataPath, que llega a AsociaOptions via UseSetting. Ademas registra
// un FakeTimeProvider propio, un FakeEmailTransport en memoria y el esquema
// de autenticacion de test (cabecera X-Test-Member).
public sealed class AsociaWebFactory(string dataPath) : WebApplicationFactory<Program>
{
    public FakeTimeProvider Time { get; } = new();

    public FakeEmailTransport Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var path = dataPath;
        builder.UseSetting("Asocia:DataPath", path);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IEmailTransport>(Emails);
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuth.Scheme;
                options.DefaultChallengeScheme = TestAuth.Scheme;
                options.DefaultForbidScheme = TestAuth.Scheme;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuth.Scheme, _ => { });
        });
    }
}
