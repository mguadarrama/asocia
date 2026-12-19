using System.Text;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Banking;
using Asocia.Infrastructure.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Asocia.Tests.Ledger;

// Buzon de justificantes (tarea 257) con un cliente IMAP falso: el procesador
// y el servicio de justificantes son los reales, contra SQLite y una carpeta
// temporal. Todos los remitentes, asuntos y ficheros son inventados.
public sealed class InboxProcessorTests
{
    private static readonly byte[] PdfBytes =
        [.. Encoding.ASCII.GetBytes("%PDF-1.7\n"), .. new byte[64]];

    [Fact]
    public async Task PdfFromTreasurer_BecomesPendingSupportingDocument()
    {
        using var harness = await Harness.CreateAsync();
        var treasurer = await harness.AddMemberAsync(
            "tesorera@example.org", AppRole.Treasurer);
        harness.Client.Messages.Add(Message(
            1,
            "tesorera@example.org",
            "Factura de la ferreteria",
            new InboxAttachment("factura.pdf", PdfBytes)));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.True(result.Enabled);
        Assert.Equal(1, result.Received);
        Assert.Equal(1, result.Saved);
        Assert.Equal(0, result.Rejected);
        Assert.Null(result.ErrorCode);

        var document = await harness.Db.SupportingDocuments.SingleAsync();
        Assert.Equal(SupportingDocumentSource.Email, document.Source);
        Assert.Equal("factura.pdf", document.OriginalFileName);
        Assert.Equal("tesorera@example.org", document.SenderEmail);
        Assert.Equal(treasurer.Id, document.UploadedByMemberId);
        Assert.Equal("Factura de la ferreteria", document.Notes);
        Assert.Equal(new DateOnly(2027, 3, 12), document.Date);
        Assert.Equal(SupportingDocumentStatus.Pending, document.Status);

        var path = Path.Combine(
            harness.DataPath, "uploads", "documents", document.StoredFileName);
        Assert.True(File.Exists(path));

        var archived = Assert.Single(harness.Client.Archived);
        Assert.Equal(1u, archived.Uid);
        Assert.Equal(InboxFolder.Processed, archived.Folder);

        var status = harness.Status.Snapshot(enabled: true);
        Assert.Equal("Working", status.State);
        Assert.NotNull(status.LastReadAtUtc);
        Assert.Null(status.LastErrorCode);
    }

    [Fact]
    public async Task AllowedSenderFromConfiguration_IsAccepted()
    {
        using var harness = await Harness.CreateAsync(
            allowedSenders: "Facturas <proveedor@example.org>");
        harness.Client.Messages.Add(Message(
            2,
            "proveedor@example.org",
            "Ticket",
            new InboxAttachment("ticket.jpg", [0xFF, 0xD8, 0xFF, 0xE0])));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.Equal(1, result.Saved);
        var document = await harness.Db.SupportingDocuments.SingleAsync();
        Assert.Equal(SupportingDocumentSource.Email, document.Source);
        Assert.Null(document.UploadedByMemberId);
        Assert.Equal("proveedor@example.org", document.SenderEmail);
        var archived = Assert.Single(harness.Client.Archived);
        Assert.Equal(2u, archived.Uid);
        Assert.Equal(InboxFolder.Processed, archived.Folder);
    }

    [Fact]
    public async Task SenderWithoutTreasuryRole_IsRejectedWithoutSavingAnything()
    {
        using var harness = await Harness.CreateAsync();
        await harness.AddMemberAsync("secretaria@example.org", AppRole.Secretary);
        await harness.AddMemberAsync("socia@example.org");
        harness.Client.Messages.Add(Message(
            3,
            "socia@example.org",
            "Factura",
            new InboxAttachment("factura.pdf", PdfBytes)));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Saved);
        Assert.Equal(1, result.Rejected);
        Assert.Empty(harness.Db.SupportingDocuments);
        var archived = Assert.Single(harness.Client.Archived);
        Assert.Equal(3u, archived.Uid);
        Assert.Equal(InboxFolder.Rejected, archived.Folder);
    }

    [Fact]
    public async Task TreasurerWhoHasLeft_IsRejected()
    {
        using var harness = await Harness.CreateAsync();
        var former = await harness.AddMemberAsync("tesorera@example.org", AppRole.Treasurer);
        former.LeftOn = new DateOnly(2027, 1, 31);
        await harness.Db.SaveChangesAsync();
        harness.Client.Messages.Add(Message(
            4,
            "tesorera@example.org",
            "Factura",
            new InboxAttachment("factura.pdf", PdfBytes)));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.Equal(0, result.Saved);
        Assert.Equal(1, result.Rejected);
        Assert.Empty(harness.Db.SupportingDocuments);
    }

    [Fact]
    public async Task MessageWithoutAttachments_IsIgnoredAndArchived()
    {
        using var harness = await Harness.CreateAsync();
        await harness.AddMemberAsync("tesorero@example.org", AppRole.Treasurer);
        harness.Client.Messages.Add(Message(
            4, "tesorero@example.org", "Sin adjuntos"));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Saved);
        Assert.Empty(harness.Db.SupportingDocuments);
        var archived = Assert.Single(harness.Client.Archived);
        Assert.Equal(4u, archived.Uid);
        Assert.Equal(InboxFolder.Processed, archived.Folder);
    }

    [Fact]
    public async Task UnsupportedAttachment_IsIgnoredWithoutSavingIt()
    {
        using var harness = await Harness.CreateAsync();
        await harness.AddMemberAsync("tesorero@example.org", AppRole.Treasurer);
        harness.Client.Messages.Add(Message(
            5,
            "tesorero@example.org",
            "Html disfrazado",
            new InboxAttachment(
                "factura.pdf",
                Encoding.ASCII.GetBytes("<html><script>alert(1)</script></html>"))));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Saved);
        Assert.Empty(harness.Db.SupportingDocuments);
        var archived = Assert.Single(harness.Client.Archived);
        Assert.Equal(5u, archived.Uid);
        Assert.Equal(InboxFolder.Processed, archived.Folder);
    }

    [Fact]
    public async Task TooLargeAttachment_IsIgnoredWithoutSavingIt()
    {
        using var harness = await Harness.CreateAsync(maxBytes: 16);
        await harness.AddMemberAsync("tesorero@example.org", AppRole.Treasurer);
        harness.Client.Messages.Add(Message(
            6,
            "tesorero@example.org",
            "Factura enorme",
            new InboxAttachment("factura.pdf", PdfBytes)));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.Equal(1, result.Received);
        Assert.Equal(0, result.Saved);
        Assert.Empty(harness.Db.SupportingDocuments);
    }

    [Fact]
    public async Task DisabledInbox_DoesNotConnectNorSaveAnything()
    {
        using var harness = await Harness.CreateAsync(enabled: false);
        harness.Client.ConnectError =
            new InvalidOperationException("No se tenia que conectar.");

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.False(result.Enabled);
        Assert.Equal(0, harness.Client.Connections);
        Assert.Empty(harness.Db.SupportingDocuments);
    }

    [Fact]
    public async Task ConnectionError_IsRecordedAndDoesNotThrow()
    {
        using var harness = await Harness.CreateAsync();
        harness.Client.ConnectError = new InboxClientException(
            InboxErrorCodes.ConnectionFailed, new IOException("sin conexion"));

        var result = await harness.Processor.ProcessOnceAsync();

        Assert.True(result.Enabled);
        Assert.Equal(InboxErrorCodes.ConnectionFailed, result.ErrorCode);

        var status = harness.Status.Snapshot(enabled: true);
        Assert.Equal("Error", status.State);
        Assert.Equal(InboxErrorCodes.ConnectionFailed, status.LastErrorCode);
        Assert.NotNull(status.LastErrorAtUtc);
    }

    private static InboxMessage Message(
        uint uid,
        string from,
        string subject,
        params InboxAttachment[] attachments) =>
        new(
            uid,
            from,
            subject,
            new DateTime(2027, 3, 12, 9, 30, 0, DateTimeKind.Utc),
            attachments);

    private sealed class Harness : IDisposable
    {
        private readonly TempDataPath _data;

        private Harness(TempDataPath data)
        {
            _data = data;
            DataPath = data.Path;
        }

        public string DataPath { get; }

        public FakeTimeProvider Time { get; } = new();

        public FakeInboxClient Client { get; } = new();

        public InboxStatusStore Status { get; } = new();

        public AsociaDbContext Db { get; private set; } = null!;

        public InboxProcessor Processor { get; private set; } = null!;

        public static async Task<Harness> CreateAsync(
            bool enabled = true,
            string? allowedSenders = null,
            long? maxBytes = null)
        {
            var harness = new Harness(new TempDataPath());
            var options = new DbContextOptionsBuilder<AsociaDbContext>()
                .UseSqlite($"Data Source={Path.Combine(harness.DataPath, "app.db")}")
                .Options;
            harness.Db = new AsociaDbContext(options);

            var dataOptions = Options.Create(new AsociaOptions { DataPath = harness.DataPath });
            var initializer = new DatabaseInitializer(dataOptions, harness.Time);
            await initializer.InitializeAsync(harness.Db);

            var inboxOptions = new InboxOptions
            {
                Imap = new ImapOptions
                {
                    Host = enabled ? "imap.example.org" : null,
                },
                AllowedSenders = allowedSenders,
            };
            var documentOptions = new SupportingDocumentOptions
            {
                MaxBytes = maxBytes ?? SupportingDocumentFile.DefaultMaxBytes,
            };
            // El caso de uso de Core con los adaptadores reales, como en el
            // contenedor.
            var storage = new FileDocumentStorage(dataOptions);
            var documents = new SupportingDocumentService(
                new EfSupportingDocumentRepository(harness.Db),
                new EfBankMovementRepository(harness.Db),
                new EfCashMovementRepository(harness.Db),
                new SupportingDocumentQueryService(harness.Db, storage),
                storage,
                new EfUnitOfWork(harness.Db),
                harness.Time,
                documentOptions);

            var inbox = Options.Create(inboxOptions);
            harness.Processor = new InboxProcessor(
                documents,
                harness.Client,
                new EfInboxSenderDirectory(harness.Db),
                new InboxOptionsSettings(inbox),
                new InboxMonitor(harness.Status, NullLogger<InboxProcessor>.Instance),
                harness.Time);

            return harness;
        }

        public async Task<Member> AddMemberAsync(string email, AppRole? role = null)
        {
            var member = TestData.Member(email: email, time: Time);
            Db.Members.Add(member);
            await Db.SaveChangesAsync();

            if (role is { } value)
            {
                Db.MemberRoles.Add(TestData.Role(member.Id, value));
                await Db.SaveChangesAsync();
            }

            return member;
        }

        public void Dispose()
        {
            Db.Dispose();
            _data.Dispose();
        }
    }

    private sealed class FakeInboxClient : IInboxClient
    {
        public List<InboxMessage> Messages { get; } = [];

        public List<(uint Uid, InboxFolder Folder)> Archived { get; } = [];

        public Exception? ConnectError { get; set; }

        public int Connections { get; private set; }

        public Task<IInboxSession> ConnectAsync(CancellationToken ct = default)
        {
            Connections++;
            return ConnectError is null
                ? Task.FromResult<IInboxSession>(new Session(this))
                : Task.FromException<IInboxSession>(ConnectError);
        }

        private sealed class Session(FakeInboxClient owner) : IInboxSession
        {
            public Task<IReadOnlyList<InboxMessage>> FetchUnreadAsync(
                CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyList<InboxMessage>>([.. owner.Messages]);

            public Task ArchiveAsync(
                InboxMessage message,
                InboxFolder folder,
                CancellationToken ct = default)
            {
                owner.Archived.Add((message.Uid, folder));
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}

// Sin Inbox:Imap:Host el servicio en segundo plano termina sin pedir ningun
// scope ni conectarse a ningun sitio: el buzon esta apagado.
public sealed class InboxBackgroundServiceTests
{
    [Fact]
    public async Task WithoutHost_DoesNotStartAnyCycle()
    {
        var scopes = new RecordingScopeFactory();
        var service = new SupportingDocumentInboxService(
            scopes,
            Options.Create(new InboxOptions()),
            new InboxStatusStore(),
            new FakeTimeProvider(),
            NullLogger<SupportingDocumentInboxService>.Instance);

        await service.StartAsync(CancellationToken.None);
        Assert.NotNull(service.ExecuteTask);
        await service.ExecuteTask.WaitAsync(TimeSpan.FromSeconds(5));
        await service.StopAsync(CancellationToken.None);

        Assert.True(service.ExecuteTask.IsCompletedSuccessfully);
        Assert.Equal(0, scopes.Calls);
    }

    private sealed class RecordingScopeFactory : IServiceScopeFactory
    {
        public int Calls { get; private set; }

        public IServiceScope CreateScope()
        {
            Calls++;
            throw new InvalidOperationException("No se tenia que crear un scope.");
        }
    }
}
