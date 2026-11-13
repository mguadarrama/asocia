using Asocia.E2E.Support;
using Asocia.Web.Auth;
using Asocia.Web.Navigation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.E2E.Settings;

// Como KestrelFactory, pero con una entrada de menú de prueba con política
// Treasury para comprobar que un tesorero la ve. Vive aquí (no en Support/)
// porque esa carpeta es un contrato compartido.
internal sealed class TreasuryMenuFactory : WebApplicationFactory<Program>
{
    public string DataPath { get; } =
        Path.Combine(Path.GetTempPath(), "asocia-e2e", Guid.NewGuid().ToString("N", null));

    public TreasuryMenuFactory()
    {
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Asocia:DataPath", DataPath);
        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestAuth.Scheme;
                options.DefaultChallengeScheme = TestAuth.Scheme;
                options.DefaultForbidScheme = TestAuth.Scheme;
            }).AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuth.Scheme, _ => { });
            services.AddSingleton(new NavigationItem(
                "/Settings/Association", typeof(TreasuryNavText), "TestNav_Treasury_Entry", Policies.Treasury, 5));
        });
    }
}
