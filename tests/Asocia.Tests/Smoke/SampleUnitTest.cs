using Asocia.Web.Configuration;

namespace Asocia.Tests.Smoke;

// Prueba unitaria trivial del esqueleto.
public sealed class SampleUnitTest
{
    [Fact]
    public void Defaults_MatchExpectedValues()
    {
        var options = new AsociaOptions();

        Assert.Equal("/data", options.DataPath);
        Assert.Equal("es", options.DefaultCulture);
    }
}
