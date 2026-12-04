using System.Text.Json;
using Asocia.Core.Members;
using Asocia.Tests.Api;
using Asocia.Tests.Support;

namespace Asocia.Tests.Banking.Api;

// /api/v1/bank-movements devuelve la fecha valor distinta de la fecha y los
// textos del banco tal cual (sin escaparlos como HTML ni romper el JSON).
// Datos inventados.
public sealed class BankMovementApiTextTests
{
    [Fact]
    public async Task List_ReturnsValueDateAndBankTextWithoutHtmlEscaping()
    {
        using var fixture = new ApiFixture();
        var treasurer = await fixture.AddMemberAsync(role: AppRole.Treasurer);
        var accountId = await BankingPagesHelper.SeedAccountAsync(fixture.Services);
        await BankingPagesHelper.SeedTransactionAsync(
            fixture.Services,
            accountId,
            10m,
            movement: "TRANSFER & <b>ALT</b>",
            details: "<script>alert('x')</script> & Cia",
            bookingDate: new DateOnly(2027, 3, 12),
            valueDate: new DateOnly(2027, 3, 10));
        using var client = fixture.AuthenticatedClient(treasurer.Id);

        var response = await client.GetAsync($"/api/v1/bank-movements?accountId={accountId}");

        response.EnsureSuccessStatusCode();
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var raw = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(raw);
        var row = body.RootElement.GetProperty("rows")[0];

        Assert.Equal("2027-03-12", row.GetProperty("bookingDate").GetString());
        Assert.Equal("2027-03-10", row.GetProperty("valueDate").GetString());
        Assert.Equal("TRANSFER & <b>ALT</b>", row.GetProperty("movement").GetString());
        Assert.Equal(
            "<script>alert('x')</script> & Cia",
            row.GetProperty("details").GetString());

        // Nada de entidades HTML: el cliente recibe el texto, no &lt; ni &amp;.
        Assert.DoesNotContain("&lt;", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("&amp;", raw, StringComparison.Ordinal);
    }
}
