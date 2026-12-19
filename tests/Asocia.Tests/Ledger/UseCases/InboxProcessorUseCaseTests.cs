using System.Text;
using Asocia.Core.Ledger;
using Asocia.Core.Members;

namespace Asocia.Tests.Ledger.UseCases;

// InboxProcessor de Core con un buzón, un directorio de remitentes y un
// monitor falsos, y SupportingDocumentService de Core sobre fakes.
// InboxProcessorTests prueba lo mismo contra SQLite y una carpeta temporal.
public sealed class InboxProcessorUseCaseTests
{
    private static readonly byte[] Pdf = [.. Encoding.ASCII.GetBytes("%PDF-1.7\n"), .. new byte[32]];

    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task TreasurerAttachment_IsSavedAndMessageArchived()
    {
        _world.Fees.Members.AddMember(5, email: "tresorera@example.org", roles: AppRole.Treasurer);
        _world.InboxClient.Messages.Add(Message(1, "Tresorera <TRESORERA@example.org>", Attachment("f.pdf", Pdf)));

        var result = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Equal(InboxPollResult.Completed(1, 1, 0), result);
        var document = Assert.Single(_world.Documents.Documents);
        Assert.Equal(5, document.UploadedByMemberId);
        Assert.Equal("tresorera@example.org", document.SenderEmail);
        Assert.Equal(SupportingDocumentSource.Email, document.Source);
        Assert.Equal("Assumpte inventat", document.Notes);
        Assert.Equal(new DateOnly(2027, 3, 12), document.Date);
        Assert.Equal([(1u, InboxFolder.Processed)], _world.InboxClient.Archived);
        Assert.Equal(["read"], _world.InboxMonitor.Events);
        Assert.Equal(LedgerRules.InboxSenderRoles, Assert.Single(_world.InboxSenders.Requests));
    }

    [Fact]
    public async Task UnknownFormerOrNonTreasurySender_IsRejected()
    {
        _world.Fees.Members.AddMember(5, email: "secretaria@example.org", roles: AppRole.Secretary);
        _world.Fees.Members.AddMember(6, email: "antiga@example.org", active: false, roles: AppRole.Treasurer);
        _world.InboxClient.Messages.Add(Message(1, "secretaria@example.org", Attachment("f.pdf", Pdf)));
        _world.InboxClient.Messages.Add(Message(2, "antiga@example.org", Attachment("f.pdf", Pdf)));
        _world.InboxClient.Messages.Add(Message(3, "desconeguda@example.org", Attachment("f.pdf", Pdf)));

        var result = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Equal(InboxPollResult.Completed(3, 0, 3), result);
        Assert.Empty(_world.Documents.Documents);
        Assert.All(_world.InboxClient.Archived, a => Assert.Equal(InboxFolder.Rejected, a.Folder));
    }

    [Fact]
    public async Task ConfiguredSender_IsAcceptedWithoutMember()
    {
        _world.InboxSettings.AllowedSenders = " , Factures <proveidor@example.org>";
        _world.InboxClient.Messages.Add(Message(1, "proveidor@example.org", Attachment("t.jpg", [0xFF, 0xD8, 0xFF, 0xE0])));

        var result = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Equal(1, result.Saved);
        Assert.Null(Assert.Single(_world.Documents.Documents).UploadedByMemberId);
    }

    [Fact]
    public async Task InvalidAttachments_AreIgnoredButTheRestIsSaved()
    {
        _world.DocumentOptions.MaxBytes = 64;
        _world.Fees.Members.AddMember(5, email: "tresorer@example.org", roles: AppRole.Admin);
        _world.InboxClient.Messages.Add(Message(
            1,
            "tresorer@example.org",
            Attachment("buit.pdf", []),
            Attachment("html.pdf", Encoding.ASCII.GetBytes("<html></html>")),
            Attachment("gran.pdf", [.. Pdf, .. new byte[100]]),
            Attachment("bona.pdf", Pdf)));

        var result = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Equal(1, result.Saved);
        Assert.Single(_world.Documents.Documents);
        Assert.Equal(
            ["ignored:EmptyFile", "ignored:UnsupportedType", "ignored:TooLarge", "read"],
            _world.InboxMonitor.Events);
        Assert.Equal([(1u, InboxFolder.Processed)], _world.InboxClient.Archived);
    }

    [Fact]
    public async Task Disabled_DoesNotConnect()
    {
        _world.InboxSettings.IsEnabled = false;

        var result = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Same(InboxPollResult.Disabled, result);
        Assert.Equal(0, _world.InboxClient.Connections);
        Assert.Empty(_world.InboxSenders.Requests);
        Assert.Empty(_world.InboxMonitor.Events);
    }

    [Fact]
    public async Task ConnectionErrors_AreRecordedWithTheirCode()
    {
        _world.InboxClient.ConnectError = new InboxClientException(
            InboxErrorCodes.AuthenticationFailed, new IOException("inventat"));

        var known = await _world.InboxProcessor().ProcessOnceAsync();
        _world.InboxClient.ConnectError = new InvalidOperationException("inventat");
        var unknown = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Equal(InboxPollResult.Failed(InboxErrorCodes.AuthenticationFailed), known);
        Assert.Equal(InboxPollResult.Failed(InboxErrorCodes.Unknown), unknown);
        Assert.Equal(["failed:authentication_failed", "failed:unknown"], _world.InboxMonitor.Events);
    }

    [Fact]
    public async Task ArchiveFailure_IsRecordedAndDoesNotStopTheRound()
    {
        _world.Fees.Members.AddMember(5, email: "tresorera@example.org", roles: AppRole.Treasurer);
        _world.InboxClient.ArchiveError = new IOException("inventat");
        _world.InboxClient.Messages.Add(Message(1, "tresorera@example.org", Attachment("f.pdf", Pdf)));
        _world.InboxClient.Messages.Add(Message(2, "altra@example.org"));

        var result = await _world.InboxProcessor().ProcessOnceAsync();

        Assert.Equal(InboxPollResult.Completed(2, 1, 1), result);
        Assert.Equal(["archive-failed:Processed", "archive-failed:Rejected", "read"], _world.InboxMonitor.Events);
    }

    [Fact]
    public async Task Cancellation_IsNotSwallowed()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _world.Fees.Members.AddMember(5, email: "tresorera@example.org", roles: AppRole.Treasurer);
        _world.InboxClient.Messages.Add(Message(1, "tresorera@example.org", Attachment("f.pdf", Pdf)));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _world.InboxProcessor().ProcessOnceAsync(cancelled.Token));

        Assert.Empty(_world.InboxMonitor.Events);
    }

    [Fact]
    public void AuthorizedSenders_PrefersTheMemberAndSkipsEmptyAddresses()
    {
        var authorized = LedgerRules.AuthorizedInboxSenders(
            [new InboxSenderMember(5, " Comu@Example.org "), new InboxSenderMember(6, null)],
            "comu@example.org, ,Altre <altre@example.org>");

        Assert.Equal(2, authorized.Count);
        Assert.Equal(5, authorized["comu@example.org"]);
        Assert.Null(authorized["altre@example.org"]);
    }

    private static InboxAttachment Attachment(string name, byte[] content) => new(name, content);

    private static InboxMessage Message(uint uid, string from, params InboxAttachment[] attachments) =>
        new(uid, from, "Assumpte inventat", new DateTime(2027, 3, 12, 9, 30, 0, DateTimeKind.Utc), attachments);
}
