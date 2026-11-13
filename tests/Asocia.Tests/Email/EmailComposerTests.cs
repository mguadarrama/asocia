using Asocia.Core.Email;
using Asocia.Infrastructure.Email;

namespace Asocia.Tests.Email;

public sealed class EmailComposerTests
{
    private static EmailComposer Composer(string name = "Associacio de Prova") =>
        new(new FixedAssociationSettings(name, "contacte@example.org"));

    [Fact]
    public async Task Compose_IncludesTitle_Paragraphs_Button_AndFooter()
    {
        var body = await Composer().ComposeAsync(
            "Convocatoria d'assemblea",
            ["Primer paràgraf.", "Segon paràgraf."],
            new EmailButton("Obrir l'enllaç", "https://example.org/entrar"),
            "Reps aquest correu perquè ets soci.");

        Assert.Contains("Associacio de Prova", body.Html, StringComparison.Ordinal);
        Assert.Contains("Convocatoria d&#39;assemblea", body.Html, StringComparison.Ordinal);
        Assert.Contains("Primer par", body.Html, StringComparison.Ordinal);
        Assert.Contains("Segon par", body.Html, StringComparison.Ordinal);
        Assert.Contains("https://example.org/entrar", body.Html, StringComparison.Ordinal);
        Assert.Contains("Reps aquest correu", body.Html, StringComparison.Ordinal);
        Assert.Contains("Convocatoria d'assemblea", body.Text, StringComparison.Ordinal);
        Assert.Contains("Obrir l'enllaç: https://example.org/entrar", body.Text, StringComparison.Ordinal);
        Assert.Contains("Convocatoria d'assemblea", body.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Compose_EscapesHtml()
    {
        var body = await Composer().ComposeAsync(
            "<script>alert(1)</script>",
            ["<b>Hola</b>"],
            null,
            "Peu <fi>");

        Assert.DoesNotContain("<script>", body.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Hola</b>", body.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", body.Html, StringComparison.Ordinal);
    }
}
