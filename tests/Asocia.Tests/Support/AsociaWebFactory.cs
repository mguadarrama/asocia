using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Asocia.Tests.Support;

// Fabrica de la app para los tests: cada test usa su propia carpeta temporal
// como DataPath, que llega a AsociaOptions via UseSetting.
public sealed class AsociaWebFactory(string dataPath) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Asocia:DataPath", dataPath);
    }
}
