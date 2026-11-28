using Asocia.Core.Email;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Support;

// Fabrica de la app para los tests: cada test usa su propia carpeta temporal
// como DataPath, que llega a AsociaOptions via UseSetting. Ademas registra
// un FakeTimeProvider propio, un FakeEmailTransport en memoria y, salvo que
// UseRealAuthentication sea true, el esquema de autenticacion de test
// (cabecera X-Test-Member). Con autenticacion real la app usa su cookie,
// lo que permite probar redirecciones al login.
public sealed class AsociaWebFactory(string dataPath) : WebApplicationFactory<Program>
{
    public FakeTimeProvider Time { get; } = new();

    public FakeEmailTransport Emails { get; } = new();

    public bool UseRealAuthentication { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var path = dataPath;
        builder.UseSetting("Asocia:DataPath", path);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IEmailTransport>(Emails);
            if (!UseRealAuthentication)
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = TestAuth.Scheme;
                    options.DefaultChallengeScheme = TestAuth.Scheme;
                    options.DefaultForbidScheme = TestAuth.Scheme;
                }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuth.Scheme, _ => { });
            }
        });
    }
}
