using System.Text;
using Asocia.Core.Ledger;

namespace Asocia.Tests.Ledger.UseCases;

// SupportingDocumentService de Core con repositorios, almacenamiento y
// lecturas falsos. SupportingDocumentTests y SupportingDocumentApiTests
// prueban lo mismo contra SQLite y una carpeta temporal.
public sealed class SupportingDocumentUseCaseTests
{
    private static readonly byte[] Pdf = [.. Encoding.ASCII.GetBytes("%PDF-1.7\n"), .. new byte[32]];

    private readonly LedgerWorld _world = new();

    [Fact]
    public async Task Upload_DetectsTypeStoresFileAndSavesRecord()
    {
        var item = await _world.SupportingDocumentService().UploadAsync(Upload(
            Pdf, "carpeta/../factura gener.pdf", notes: "  Ferreteria  ", sender: "  Tresorera@Example.ORG ",
            source: SupportingDocumentSource.Email, memberId: 7));

        var document = Assert.Single(_world.Documents.Documents);
        Assert.Equal(SupportingDocumentFile.Pdf, document.ContentType);
        Assert.EndsWith(".pdf", document.StoredFileName);
        Assert.Equal(32, document.StoredFileName.Length - ".pdf".Length);
        Assert.Equal(Pdf, _world.Storage.Files[document.StoredFileName]);
        Assert.Equal(Pdf.Length, document.SizeBytes);
        Assert.Equal("Ferreteria", document.Notes);
        Assert.Equal("tresorera@example.org", document.SenderEmail);
        Assert.Equal(SupportingDocumentSource.Email, document.Source);
        Assert.Equal(7, document.UploadedByMemberId);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, document.UploadedAtUtc);
        Assert.Equal(document.Id, item.Id);
        Assert.Equal(SupportingDocumentStatus.Pending, item.Status);
        Assert.Equal("factura gener.pdf", document.OriginalFileName);
    }

    [Fact]
    public async Task Upload_LinkedToExistingTargets()
    {
        _world.BankTransactions.AddTransaction(3, -10m);
        _world.Entries.AddEntry(4, 1, -10m);

        var bank = await _world.SupportingDocumentService().UploadAsync(Upload(Pdf, bankId: 3));
        var cash = await _world.SupportingDocumentService().UploadAsync(Upload(Pdf, cashId: 4));

        Assert.Equal(SupportingDocumentTargetKind.BankTransaction, bank.TargetKind);
        Assert.Equal(SupportingDocumentTargetKind.CashEntry, cash.TargetKind);
        Assert.Equal(2, _world.Storage.Files.Count);
    }

    [Theory]
    [InlineData("conflict", SupportingDocumentErrorCode.TargetConflict)]
    [InlineData("bank", SupportingDocumentErrorCode.TargetNotFound)]
    [InlineData("cash", SupportingDocumentErrorCode.TargetNotFound)]
    [InlineData("empty", SupportingDocumentErrorCode.EmptyFile)]
    [InlineData("declared-large", SupportingDocumentErrorCode.TooLarge)]
    [InlineData("real-large", SupportingDocumentErrorCode.TooLarge)]
    [InlineData("html", SupportingDocumentErrorCode.UnsupportedType)]
    public async Task Upload_Invalid_IsRejectedWithoutFileNorRecord(
        string kind, SupportingDocumentErrorCode expected)
    {
        _world.DocumentOptions.MaxBytes = 64;
        var upload = kind switch
        {
            "conflict" => Upload(Pdf, bankId: 1, cashId: 1),
            "bank" => Upload(Pdf, bankId: 99),
            "cash" => Upload(Pdf, cashId: 99),
            "empty" => Upload([], declaredSize: 0),
            "declared-large" => Upload(Pdf, declaredSize: 65),
            "real-large" => Upload([.. Pdf, .. new byte[100]], declaredSize: 10),
            _ => Upload(Encoding.ASCII.GetBytes("<html></html>")),
        };

        var error = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            _world.SupportingDocumentService().UploadAsync(upload));

        Assert.Equal(expected, error.Code);
        Assert.Empty(_world.Storage.Files);
        Assert.Empty(_world.Documents.Documents);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Upload_DatabaseFailure_DeletesTheStoredFile()
    {
        _world.UnitOfWork.FailOnSave = new InvalidOperationException("base de datos caiguda");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _world.SupportingDocumentService().UploadAsync(Upload(Pdf)));

        Assert.Empty(_world.Storage.Files);
        Assert.Single(_world.Storage.Deleted);
    }

    [Fact]
    public async Task LinkAndUnlink_KeepOnlyOneTarget()
    {
        var document = _world.Documents.AddDocument(1);
        _world.BankTransactions.AddTransaction(3, -10m);
        _world.Entries.AddEntry(4, 1, -10m);
        var service = _world.SupportingDocumentService();

        await service.LinkToBankTransactionAsync(1, 3);
        Assert.Equal((3, (int?)null), (document.BankTransactionId!.Value, document.CashEntryId));
        await service.LinkToCashEntryAsync(1, 4);
        Assert.Equal(((int?)null, 4), (document.BankTransactionId, document.CashEntryId!.Value));
        var unlinked = await service.UnlinkAsync(1);

        Assert.Null(document.BankTransactionId);
        Assert.Null(document.CashEntryId);
        Assert.Equal(SupportingDocumentStatus.Pending, unlinked.Status);
        Assert.Equal(3, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Link_MissingDocumentOrTarget_IsRejected()
    {
        _world.Documents.AddDocument(1);
        var service = _world.SupportingDocumentService();

        var noDocument = await Assert.ThrowsAsync<SupportingDocumentException>(() => service.LinkToCashEntryAsync(9, 1));
        var noBank = await Assert.ThrowsAsync<SupportingDocumentException>(() => service.LinkToBankTransactionAsync(1, 9));
        var noCash = await Assert.ThrowsAsync<SupportingDocumentException>(() => service.LinkToCashEntryAsync(1, 9));
        var noUnlink = await Assert.ThrowsAsync<SupportingDocumentException>(() => service.UnlinkAsync(9));

        Assert.Equal(SupportingDocumentErrorCode.NotFound, noDocument.Code);
        Assert.Equal(SupportingDocumentErrorCode.TargetNotFound, noBank.Code);
        Assert.Equal(SupportingDocumentErrorCode.TargetNotFound, noCash.Code);
        Assert.Equal(SupportingDocumentErrorCode.NotFound, noUnlink.Code);
        Assert.Equal(0, _world.UnitOfWork.SaveCount);
    }

    [Fact]
    public async Task Delete_RemovesRecordFirstAndThenTheFile()
    {
        _world.Documents.AddDocument(1, "abc.pdf");
        _world.Storage.Files["abc.pdf"] = Pdf;
        var savesWhenDeleted = -1;
        _world.UnitOfWork.Saving += () => savesWhenDeleted = _world.Storage.Deleted.Count;

        await _world.SupportingDocumentService().DeleteAsync(1);

        Assert.Empty(_world.Documents.Documents);
        Assert.Equal(["abc.pdf"], _world.Storage.Deleted);
        Assert.Equal(0, savesWhenDeleted);
        var error = await Assert.ThrowsAsync<SupportingDocumentException>(() =>
            _world.SupportingDocumentService().DeleteAsync(1));
        Assert.Equal(SupportingDocumentErrorCode.NotFound, error.Code);
    }

    [Fact]
    public async Task Reads_AreForwardedToQueries()
    {
        var service = _world.SupportingDocumentService();

        await service.GetAsync(1);
        await service.OpenAsync(2);
        await service.ListPendingAsync();
        await service.ListForBankTransactionAsync(3);
        await service.ListForCashEntryAsync(4);
        await service.ProposeAsync(5);

        Assert.Equal(["get:1", "open:2", "pending", "bank:3", "cash:4", "propose:5"], _world.DocumentQueries.Calls);
    }

    private static SupportingDocumentUpload Upload(
        byte[] content,
        string fileName = "factura.pdf",
        long? declaredSize = null,
        int? bankId = null,
        int? cashId = null,
        string? notes = null,
        string? sender = null,
        SupportingDocumentSource source = SupportingDocumentSource.Manual,
        int? memberId = null) =>
        new(
            fileName,
            new MemoryStream(content),
            declaredSize ?? content.Length,
            Notes: notes,
            UploadedByMemberId: memberId,
            Source: source,
            BankTransactionId: bankId,
            CashEntryId: cashId,
            SenderEmail: sender);
}
