using Asocia.Core.Fees;

namespace Asocia.Tests.Fees.UseCases;

// ReceiptService y ReceiptSynchronizer de Core con repositorios falsos. Los
// tests de integración (ReceiptServiceTests, ReceiptApiTests) prueban lo
// mismo contra SQLite.
public sealed class ReceiptUseCaseTests
{
    private readonly FeesWorld _world = new();

    private Receipt Issued(FeeCharge charge, int year, int sequence) =>
        AddReceipt(charge, year, sequence, ReceiptStatus.Issued);

    private Receipt AddReceipt(FeeCharge charge, int year, int sequence, ReceiptStatus status)
    {
        var receipt = new Receipt
        {
            Id = 100 + sequence,
            Number = $"{year:D4}-{sequence:D4}",
            Year = year,
            Sequence = sequence,
            FeeChargeId = charge.Id,
            MemberId = charge.MemberId,
            Status = status,
        };
        _world.Receipts.Receipts.Add(receipt);
        return receipt;
    }

    [Fact]
    public async Task EmitPending_AnnulsUnpaidAndEmitsCorrelativeNumbersInChargeOrder()
    {
        _world.Members.AddMember(1);
        var unpaid = _world.Charge(1, amount: 20m);
        var stale = Issued(unpaid, 2027, 3);
        var paidA = _world.Charge(1, amount: 20m, payments: [20m]);
        var paidB = _world.Charge(1, amount: 30m, payments: [10m, 20m]);

        var emitted = await _world.ReceiptService().EmitPendingAsync();

        Assert.Equal(2, emitted);
        Assert.Equal(ReceiptStatus.Cancelled, stale.Status);
        Assert.Equal(ReceiptCancelReasons.PaymentRemoved, stale.CancelReason);
        var byCharge = _world.Receipts.Receipts
            .Where(r => r.Status == ReceiptStatus.Issued)
            .ToDictionary(r => r.FeeChargeId, r => r.Number);
        Assert.Equal("2027-0004", byCharge[paidA.Id]);
        Assert.Equal("2027-0005", byCharge[paidB.Id]);
        Assert.All(_world.Receipts.SequenceReadsInTransaction, Assert.True);
        Assert.Equal(1, _world.UnitOfWork.TransactionsCommitted);

        // Idempotente.
        Assert.Equal(0, await _world.ReceiptService().EmitPendingAsync());
    }

    [Fact]
    public async Task EmitPending_EmitsAgainAfterManualCancellation()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m, payments: [20m]);
        var manual = AddReceipt(charge, 2027, 1, ReceiptStatus.Cancelled);
        manual.BlocksAutoReissue = true;

        // La sincronización automática respeta el bloqueo…
        await _world.Synchronizer().SyncAfterPaymentRecordedAsync(charge.Id, CancellationToken.None);
        Assert.Single(_world.Receipts.Receipts);

        // …pero «Emitir recibos pendientes» emite otro con número nuevo.
        Assert.Equal(1, await _world.ReceiptService().EmitPendingAsync());
        Assert.Contains(_world.Receipts.Receipts, r => r.Number == "2027-0002" && r.Status == ReceiptStatus.Issued);
    }

    [Fact]
    public async Task SyncAfterPaymentRemoved_StillFullyPaid_KeepsReceipt()
    {
        var charge = _world.Charge(1, amount: 20m, payments: [20m, 5m]);
        var receipt = Issued(charge, 2027, 1);

        await _world.ReceiptService().SyncAfterPaymentRemovedAsync(charge.Id);

        Assert.Equal(ReceiptStatus.Issued, receipt.Status);
    }

    [Fact]
    public async Task SyncAfterPaymentRemoved_NotPaid_AnnulsAndClearsBlock()
    {
        var charge = _world.Charge(1, amount: 20m, payments: [5m]);
        var issued = Issued(charge, 2027, 2);
        var blocked = AddReceipt(charge, 2027, 1, ReceiptStatus.Cancelled);
        blocked.BlocksAutoReissue = true;

        await _world.ReceiptService().SyncAfterPaymentRemovedAsync(charge.Id);

        Assert.Equal(ReceiptStatus.Cancelled, issued.Status);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, issued.CancelledAtUtc);
        Assert.False(blocked.BlocksAutoReissue);
    }

    [Fact]
    public async Task SyncInsideCallerTransaction_IsPassThrough()
    {
        _world.Members.AddMember(1);
        var charge = _world.Charge(1, amount: 20m, payments: [20m]);

        await using (await _world.UnitOfWork.BeginTransactionAsync())
        {
            await _world.ReceiptService().SyncAfterPaymentRecordedAsync(charge.Id);
            Assert.Equal(1, _world.UnitOfWork.NestedTransactionsBegun);
        }

        Assert.Equal(0, _world.UnitOfWork.TransactionsCommitted);
        Assert.Single(_world.Receipts.Receipts);
    }

    [Fact]
    public async Task Emission_UsesIssuerDataLocalYearAndMemberCulture()
    {
        var member = _world.Members.AddMember(1, number: 31);
        member.PreferredCulture = "es-ES";
        member.NationalId = "00000000T";
        _world.Members.AddMember(2);
        _world.Issuer.IssuedOn = new DateOnly(2028, 1, 1);
        Issued(_world.Charge(2), 2027, 9);
        var charge = _world.Charge(1, amount: 20m, payments: [20m]);
        var other = _world.Charge(2, amount: 20m, payments: [20m]);

        await _world.ReceiptService().SyncAfterPaymentRecordedAsync(charge.Id);
        await _world.ReceiptService().SyncAfterPaymentRecordedAsync(other.Id);

        var first = Assert.Single(_world.Receipts.Receipts, r => r.FeeChargeId == charge.Id);
        Assert.Equal("2028-0001", first.Number);
        Assert.Equal(2028, first.Year);
        Assert.Equal("es", first.Culture);
        Assert.Equal(member.FullName, first.MemberName);
        Assert.Equal(31, first.MemberNumber);
        Assert.Equal("00000000T", first.MemberNationalId);
        Assert.Equal("Associació Inventada", first.EntityName);
        Assert.Equal("2028-0002", Assert.Single(_world.Receipts.Receipts, r => r.FeeChargeId == other.Id).Number);
        Assert.Equal("ca", Assert.Single(_world.Receipts.Receipts, r => r.FeeChargeId == other.Id).Culture);
    }

    [Fact]
    public async Task Cancel_Manually_SetsFlagsAndRejectsRepeats()
    {
        var receipt = Issued(_world.Charge(1, payments: [20m]), 2027, 1);
        var service = _world.ReceiptService();

        var noReason = await Assert.ThrowsAsync<FeeValidationException>(
            () => service.CancelAsync(new ReceiptCancelCommand(receipt.Id, " ")));
        await service.CancelAsync(new ReceiptCancelCommand(receipt.Id, "  Dades errònies "));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CancelAsync(new ReceiptCancelCommand(receipt.Id, "Una altra")));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.CancelAsync(new ReceiptCancelCommand(999, "Motiu")));

        Assert.Equal(FeeRuleCode.ReceiptReasonRequired, Assert.Single(noReason.Violations).Code);
        Assert.Equal(ReceiptStatus.Cancelled, receipt.Status);
        Assert.Equal("Dades errònies", receipt.CancelReason);
        Assert.True(receipt.IsManualCancellation);
        Assert.True(receipt.BlocksAutoReissue);
        Assert.Equal(_world.Time.GetUtcNow().UtcDateTime, receipt.CancelledAtUtc);
    }

    [Fact]
    public async Task Reads_AreForwardedToTheQueryService()
    {
        var service = _world.ReceiptService();

        await service.GetByChargeAsync(1);
        await service.GetByIdAsync(2);
        await service.GetDetailsAsync(3);

        Assert.Equal(["charge:1", "id:2", "details:3"], _world.ReceiptQueries.Calls);
        Assert.Equal(0, _world.UnitOfWork.TransactionsBegun);
    }
}
