using Asocia.Core.Email;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Email;

// Transporte falso de ajustes: la app real lee AssociationSettings de la
// base de datos (tarea 010); aqui basta un nombre y un contacto fijos.
internal sealed class FixedAssociationSettings(string name, string? contactEmail) : IAssociationSettingsProvider
{
    public Task<AssociationSettings> GetAsync(CancellationToken ct = default) =>
        Task.FromResult(
            new AssociationSettings
            {
                Id = 1,
                Name = name,
                ContactEmail = contactEmail,
                UpdatedAtUtc = DateTime.UtcNow,
            });

    public void Invalidate()
    {
    }
}

public sealed class SmtpTransportTests
{
    private static SmtpEmailTransport Transport(
        string? host = "smtp.example.org",
        string? fromAddress = "no-reply@example.org",
        string? fromName = null,
        string? replyTo = null,
        string associationName = "Associacio de Prova",
        string? contactEmail = "contacte@example.org") =>
        new(
            Options.Create(
                new EmailOptions
                {
                    Smtp = new SmtpOptions { Host = host },
                    FromAddress = fromAddress,
                    FromName = fromName,
                    ReplyTo = replyTo,
                }),
            new FixedAssociationSettings(associationName, contactEmail));

    private static EmailMessage Sample() =>
        new("socia1@example.org", "Marta Puig Soler", "Convocatoria", "<p>Hola</p>", "Hola", "notice");

    // Criterio 5: el email llega con From y Reply-To distintos cuando se
    // configuran asi.
    [Fact]
    public async Task CreateMessage_UsesConfiguredFrom_AndReplyTo()
    {
        var transport = Transport(fromName: "Bustia de l'associacio", replyTo: "contacte@example.org");

        var mime = await transport.CreateMessageAsync(Sample());

        Assert.Equal("no-reply@example.org", mime.From.OfType<MimeKit.MailboxAddress>().Single().Address);
        Assert.Equal("Bustia de l'associacio", mime.From.OfType<MimeKit.MailboxAddress>().Single().Name);
        Assert.Equal("contacte@example.org", mime.ReplyTo.OfType<MimeKit.MailboxAddress>().Single().Address);
        Assert.Equal("socia1@example.org", mime.To.OfType<MimeKit.MailboxAddress>().Single().Address);
        Assert.Contains(mime.BodyParts.OfType<MimeKit.TextPart>(), p => p.IsHtml);
        Assert.Contains(mime.BodyParts.OfType<MimeKit.TextPart>(), p => p.IsPlain);
    }

    [Fact]
    public async Task CreateMessage_FallsBackToAssociationName_AndContactEmail()
    {
        var transport = Transport(fromName: null, replyTo: null);

        var mime = await transport.CreateMessageAsync(Sample());

        Assert.Equal("Associacio de Prova", mime.From.OfType<MimeKit.MailboxAddress>().Single().Name);
        Assert.Equal("contacte@example.org", mime.ReplyTo.OfType<MimeKit.MailboxAddress>().Single().Address);
    }

    [Fact]
    public async Task CreateMessage_WithoutSmtpConfig_Throws()
    {
        var transport = Transport(host: null, fromAddress: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.CreateMessageAsync(Sample()));
    }
}
