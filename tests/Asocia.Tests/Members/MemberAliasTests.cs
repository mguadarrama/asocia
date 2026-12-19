using System.Text;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;

namespace Asocia.Tests.Members;

// El alias en la exportación CSV. El alta, la edición y la longitud del
// alias las prueba MemberRegistryValidationUseCaseTests sin base de datos.
public sealed class MemberAliasTests
{
    [Fact]
    public void Export_IncludesAlias_AndProtectsFormula()
    {
        var member = new Member
        {
            MemberNumber = 77,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi77@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = "=SUMA(A1:A2)",
        };
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([member]));
        Assert.Contains("Alias", text, StringComparison.Ordinal);
        Assert.Contains("'=SUMA(A1:A2)", text, StringComparison.Ordinal);
    }
}
