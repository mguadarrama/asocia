using System.Text;
using Asocia.Core.Banking;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Firma y tipos admitidos: la extension y el Content-Type del navegador no
// cuentan. Datos inventados.
public sealed class SupportingDocumentFileTests
{
    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37 }, "application/pdf")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 }, "image/png")]
    public void DetectContentType_RecognizesSignatures(byte[] header, string expected)
    {
        Assert.Equal(expected, SupportingDocumentFile.DetectContentType(header));
    }

    [Fact]
    public void DetectContentType_RecognizesWebp()
    {
        var header = Encoding.ASCII.GetBytes("RIFF1234WEBPVP8 ");
        Assert.Equal(SupportingDocumentFile.Webp,
            SupportingDocumentFile.DetectContentType(header));
    }

    [Fact]
    public void DetectContentType_RecognizesHeic()
    {
        var header = new byte[24];
        Encoding.ASCII.GetBytes("....ftypheic").CopyTo(header, 0);
        Assert.Equal(SupportingDocumentFile.Heic,
            SupportingDocumentFile.DetectContentType(header));
    }

    [Theory]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("MZ")]
    [InlineData("GIF89a")]
    public void DetectContentType_RejectsAnythingElse(string text)
    {
        Assert.Null(SupportingDocumentFile.DetectContentType(Encoding.ASCII.GetBytes(text)));
    }

    [Fact]
    public void Extensions_ComeFromTheDetectedType()
    {
        Assert.Equal(".pdf", SupportingDocumentFile.ExtensionFor(SupportingDocumentFile.Pdf));
        Assert.Equal(".jpg", SupportingDocumentFile.ExtensionFor(SupportingDocumentFile.Jpeg));
        Assert.Equal(".png", SupportingDocumentFile.ExtensionFor(SupportingDocumentFile.Png));
        Assert.Equal(".heic", SupportingDocumentFile.ExtensionFor(SupportingDocumentFile.Heic));
        Assert.Equal(".webp", SupportingDocumentFile.ExtensionFor(SupportingDocumentFile.Webp));
        Assert.Throws<ArgumentException>(() =>
            SupportingDocumentFile.ExtensionFor("text/html"));
    }
}

// Servicio de justificantes contra SQLite real: subir, vincular, proponer,
// desvincular y borrar (con el fichero). Datos inventados.
[Collection("LedgerTests")]
public sealed class SupportingDocumentServiceTests : IDisposable
{
    private static readonly byte[] PdfBytes =
        [.. Encoding.ASCII.GetBytes("%PDF-1.7\n"), .. new byte[64]];

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static ISupportingDocumentService Service(IServiceProvider services) =>
        services.GetRequiredService<ISupportingDocumentService>();

    [Fact]
    public async Task Upload_DetectsPdfAndStoresRandomName()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var created = await service.UploadAsync(new SupportingDocumentUpload(
            "../../factura de la luz.PDF",
            new MemoryStream(PdfBytes),
            PdfBytes.Length,
            Amount: 42.50m,
            Date: new DateOnly(2027, 3, 10),
            Notes: "  Luz de marzo  "));

        Assert.Equal("application/pdf", created.ContentType);
        Assert.Equal("factura de la luz.PDF", created.OriginalFileName);
        Assert.Equal(SupportingDocumentStatus.Pending, created.Status);
        Assert.Equal(42.50m, created.Amount);
        Assert.Equal(new DateOnly(2027, 3, 10), created.Date);
        Assert.Equal("Luz de marzo", created.Notes);

        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.SupportingDocuments.SingleAsync();
        Assert.EndsWith(".pdf", stored.StoredFileName);
        Assert.DoesNotContain("factura", stored.StoredFileName);
        Assert.Equal(stored.StoredFileName, Path.GetFileName(stored.StoredFileName));

        var path = Path.Combine(
            _data.Path, "uploads", "documents", stored.StoredFileName);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task Upload_RejectsUnsupportedTypeEvenWithPdfExtension()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var bytes = Encoding.ASCII.GetBytes("<html><script>alert(1)</script></html>");
        var error = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            service.UploadAsync(new SupportingDocumentUpload(
                "factura.pdf", new MemoryStream(bytes), bytes.Length)));

        Assert.Equal(SupportingDocumentErrorCode.UnsupportedType, error.Code);
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Empty(db.SupportingDocuments);
        Assert.False(Directory.Exists(Path.Combine(_data.Path, "uploads", "documents"))
            && Directory.EnumerateFiles(Path.Combine(_data.Path, "uploads", "documents")).Any());
    }

    [Fact]
    public async Task Upload_RejectsEmptyAndTooLargeFiles()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var configured = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Asocia:SupportingDocuments:MaxBytes", "10"));
        using var scope = configured.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var empty = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            service.UploadAsync(new SupportingDocumentUpload(
                "vacio.pdf", new MemoryStream(), 0)));
        Assert.Equal(SupportingDocumentErrorCode.EmptyFile, empty.Code);

        var large = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            service.UploadAsync(new SupportingDocumentUpload(
                "grande.pdf", new MemoryStream(PdfBytes), PdfBytes.Length)));
        Assert.Equal(SupportingDocumentErrorCode.TooLarge, large.Code);
    }

    [Fact]
    public async Task Link_MovesBetweenBankAndCashAndNeverSetsBoth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var cashEntryId = await SeedCashEntryAsync(factory, -20m, new DateOnly(2027, 3, 10));
        var transactionId = await SeedTransactionAsync(factory, -20m, new DateOnly(2027, 3, 11));

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);
        var created = await UploadAsync(service);

        var linkedToBank = await service.LinkToBankTransactionAsync(created.Id, transactionId);
        Assert.Equal(SupportingDocumentStatus.Linked, linkedToBank.Status);
        Assert.Equal(SupportingDocumentTargetKind.BankTransaction, linkedToBank.TargetKind);
        Assert.Equal(transactionId, linkedToBank.TargetId);

        var linkedToCash = await service.LinkToCashEntryAsync(created.Id, cashEntryId);
        Assert.Equal(SupportingDocumentTargetKind.CashEntry, linkedToCash.TargetKind);
        Assert.Equal(cashEntryId, linkedToCash.TargetId);

        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.SupportingDocuments.SingleAsync();
        Assert.Null(stored.BankTransactionId);
        Assert.Equal(cashEntryId, stored.CashEntryId);

        var unlinked = await service.UnlinkAsync(created.Id);
        Assert.Equal(SupportingDocumentStatus.Pending, unlinked.Status);
        Assert.Null(unlinked.TargetKind);
    }

    [Fact]
    public async Task Database_RejectsDocumentLinkedToBankAndCash()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var cashEntryId = await SeedCashEntryAsync(factory, -20m, new DateOnly(2027, 3, 10));
        var transactionId = await SeedTransactionAsync(factory, -20m, new DateOnly(2027, 3, 10));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.SupportingDocuments.Add(new SupportingDocument
        {
            OriginalFileName = "factura.pdf",
            ContentType = SupportingDocumentFile.Pdf,
            SizeBytes = 10,
            StoredFileName = "abc.pdf",
            UploadedAtUtc = factory.Time.GetUtcNow().UtcDateTime,
            BankTransactionId = transactionId,
            CashEntryId = cashEntryId,
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task UploadWithBothTargets_IsRejected()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var cashEntryId = await SeedCashEntryAsync(factory, -20m, new DateOnly(2027, 3, 10));
        var transactionId = await SeedTransactionAsync(factory, -20m, new DateOnly(2027, 3, 10));

        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            Service(scope.ServiceProvider).UploadAsync(new SupportingDocumentUpload(
                "factura.pdf",
                new MemoryStream(PdfBytes),
                PdfBytes.Length,
                BankTransactionId: transactionId,
                CashEntryId: cashEntryId)));

        Assert.Equal(SupportingDocumentErrorCode.TargetConflict, error.Code);
    }

    [Fact]
    public async Task Propose_ByAmountAndDate_PutsMovementsWithoutDocumentsFirst()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var withDocument = await SeedTransactionAsync(factory, -42.50m, new DateOnly(2027, 3, 10));
        var withoutDocument = await SeedTransactionAsync(factory, -42.50m, new DateOnly(2027, 3, 12));
        _ = await SeedTransactionAsync(factory, -42.50m, new DateOnly(2027, 4, 30));
        _ = await SeedTransactionAsync(factory, -10m, new DateOnly(2027, 3, 11));
        var cash = await SeedCashEntryAsync(factory, -42.50m, new DateOnly(2027, 3, 9));

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var linked = await UploadAsync(service);
        await service.LinkToBankTransactionAsync(linked.Id, withDocument);

        var pending = await UploadAsync(service);
        var proposals = await service.ProposeAsync(pending.Id);

        Assert.Equal(
            [
                SupportingDocumentTargetKind.CashEntry,
                SupportingDocumentTargetKind.BankTransaction,
                SupportingDocumentTargetKind.BankTransaction,
            ],
            proposals.Select(p => p.Kind).ToArray());
        Assert.Equal(cash, proposals[0].Id);
        Assert.Equal(withoutDocument, proposals[1].Id);
        Assert.False(proposals[1].HasSupportingDocuments);
        Assert.Equal(withDocument, proposals[2].Id);
        Assert.True(proposals[2].HasSupportingDocuments);
    }

    [Fact]
    public async Task Propose_WithoutAmountOrDate_ReturnsNothing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);

        var document = await service.UploadAsync(new SupportingDocumentUpload(
            "factura.pdf", new MemoryStream(PdfBytes), PdfBytes.Length));

        Assert.Empty(await service.ProposeAsync(document.Id));
    }

    [Fact]
    public async Task Delete_RemovesTheRowAndTheFile()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);
        var created = await UploadAsync(service);

        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.SupportingDocuments.SingleAsync();
        var path = Path.Combine(_data.Path, "uploads", "documents", stored.StoredFileName);
        Assert.True(File.Exists(path));

        await service.DeleteAsync(created.Id);

        Assert.False(File.Exists(path));
        Assert.Empty(db.SupportingDocuments);
        var missing = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            service.DeleteAsync(created.Id));
        Assert.Equal(SupportingDocumentErrorCode.NotFound, missing.Code);
    }

    [Fact]
    public async Task Lists_SeparatePendingFromLinked()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var transactionId = await SeedTransactionAsync(factory, -20m, new DateOnly(2027, 3, 10));

        using var scope = factory.Services.CreateScope();
        var service = Service(scope.ServiceProvider);
        var pendingDocument = await UploadAsync(service);
        var linkedDocument = await UploadAsync(service);
        await service.LinkToBankTransactionAsync(linkedDocument.Id, transactionId);

        var pending = await service.ListPendingAsync();
        var forTransaction = await service.ListForBankTransactionAsync(transactionId);

        Assert.Equal(pendingDocument.Id, Assert.Single(pending).Id);
        Assert.Equal(linkedDocument.Id, Assert.Single(forTransaction).Id);
    }

    private static Task<SupportingDocumentItem> UploadAsync(ISupportingDocumentService service) =>
        service.UploadAsync(new SupportingDocumentUpload(
            "factura.pdf",
            new MemoryStream(PdfBytes),
            PdfBytes.Length,
            Amount: 42.50m,
            Date: new DateOnly(2027, 3, 10)));

    private static async Task<int> SeedTransactionAsync(
        AsociaWebFactory factory, decimal amount, DateOnly date)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var account = await db.BankAccounts.FirstOrDefaultAsync();
        if (account is null)
        {
            account = new BankAccount { DisplayName = "Cuenta", Iban = "ES0000000000000000000001" };
            db.BankAccounts.Add(account);
            await db.SaveChangesAsync();
        }

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = factory.Time.GetUtcNow().UtcDateTime,
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = date,
            ValueDate = date,
            Movement = "COMPRA",
            Details = "FERRETERIA",
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        return transaction.Id;
    }

    private static async Task<int> SeedCashEntryAsync(
        AsociaWebFactory factory, decimal amount, DateOnly date)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var account = new CashAccount
        {
            Name = "Caja",
            OpeningBalance = 100,
            OpeningDate = new DateOnly(2027, 1, 1),
            IsActive = true,
        };
        db.CashAccounts.Add(account);
        await db.SaveChangesAsync();

        var entry = new CashEntry
        {
            CashAccountId = account.Id,
            Date = date,
            Description = "Compra de material",
            Amount = amount,
            CreatedAtUtc = factory.Time.GetUtcNow().UtcDateTime,
        };
        db.CashEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }
}
