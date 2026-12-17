using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking;
using Asocia.Tests.Ledger;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

// Recibos de cuotas pagadas: emisión automática al pagar del todo (a
// mano, por el banco y por caja), numeración correlativa por año, copia
// de datos inmutable, anulación al quitar el pago y emisión pendiente
// de las cuotas ya pagadas antes de existir recibos. Datos inventados.
public sealed class ReceiptServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task FullPayment_EmitsReceiptWithSnapshotCopy()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5,
            firstName: "Marta", lastName: "Puig Soler");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);

        var receipt = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal("2027-0001", receipt.Number);
        Assert.Equal(2027, receipt.Year);
        Assert.Equal(1, receipt.Sequence);
        Assert.Equal(ReceiptStatus.Issued, receipt.Status);
        Assert.Equal("Marta Puig Soler", receipt.MemberName);
        Assert.Equal(5, receipt.MemberNumber);
        Assert.Equal(60, receipt.Amount);
        Assert.Equal("Cuota anual 2027", receipt.Concept);
        Assert.Equal(new DateOnly(2027, 4, 1), receipt.PaidOn);
        Assert.Equal(PaymentMethod.Cash, receipt.PaymentMethod);
        Assert.Equal("es", receipt.Culture);

        // La copia no cambia si luego cambian los datos del socio.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.Id == memberId);
            member.FirstName = "Maria";
            member.MemberNumber = 99;
            await db.SaveChangesAsync();
        }

        var after = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal("Marta Puig Soler", after.MemberName);
        Assert.Equal(5, after.MemberNumber);
    }

    [Fact]
    public async Task PartialPayments_DoNotEmit_UntilFullyPaid()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        await RecordPaymentAsync(factory.Services, chargeId, 20, PaymentMethod.Cash);
        Assert.Empty(await LoadReceiptsAsync(factory.Services, chargeId));

        await RecordPaymentAsync(factory.Services, chargeId, 40, PaymentMethod.Cash);
        var receipt = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(ReceiptStatus.Issued, receipt.Status);
        // La copia guarda los dos pagos.
        Assert.Equal(2, receipt.PaymentsDetail.Split('\n').Length);
    }

    [Fact]
    public async Task Numbering_IsSequentialPerIssueYear_WithoutGapsOrRepeats()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);

        var numbers = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
            await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.BankTransfer);
            numbers.Add((await LoadReceiptsAsync(factory.Services, chargeId)).Single().Number);
        }

        Assert.Equal(["2027-0001", "2027-0002", "2027-0003"], numbers);

        // El año es el de la emisión, no el del periodo de la cuota: una
        // cuota de 2027 pagada en enero de 2028 lleva número de 2028.
        factory.Time.SetUtcNow(new DateTimeOffset(2028, 1, 15, 10, 0, 0, TimeSpan.Zero));
        var lateChargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        await RecordPaymentAsync(factory.Services, lateChargeId, 60, PaymentMethod.BankTransfer);

        Assert.Equal(
            "2028-0001",
            (await LoadReceiptsAsync(factory.Services, lateChargeId)).Single().Number);
    }

    [Fact]
    public async Task IssueYearAndPdfDates_UseAssociationLocalDate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        // 31/12/2026 23:30 UTC = 01/01/2027 00:30 en Madrid: el recibo
        // lleva número del año nuevo aunque en UTC siga siendo diciembre.
        factory.Time.SetUtcNow(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);

        var receipt = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal("2027-0001", receipt.Number);
        Assert.Equal(2027, receipt.Year);
        Assert.Equal(1, receipt.Sequence);
        // El instante sigue guardado en UTC.
        Assert.Equal(new DateTime(2026, 12, 31, 23, 30, 0), receipt.IssuedAtUtc);

        // La fecha de anulación del PDF también va en la fecha local:
        // 01/01/2027 23:30 UTC = 02/01/2027 00:30 en Madrid.
        factory.Time.SetUtcNow(new DateTimeOffset(2027, 1, 1, 23, 30, 0, TimeSpan.Zero));
        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            await receipts.CancelAsync(new ReceiptCancelCommand(receipt.Id, "Errata"));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            var details = await receipts.GetDetailsAsync(receipt.Id);
            Assert.NotNull(details);
            Assert.Equal(new DateOnly(2027, 1, 1), details.IssuedOn);
            Assert.Equal(new DateOnly(2027, 1, 2), details.CancelledOn);
            Assert.Equal(new DateTime(2027, 1, 1, 23, 30, 0), details.CancelledAtUtc);
        }
    }

    [Fact]
    public async Task RemovePayment_AnnulsReceipt_AndRepaymentEmitsNewNumber()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        var payment = await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);
        var first = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));

        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.RemovePaymentAsync(payment.Id);
        }

        var annulled = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(first.Number, annulled.Number);
        Assert.Equal(ReceiptStatus.Cancelled, annulled.Status);
        Assert.Equal(ReceiptCancelReasons.PaymentRemoved, annulled.CancelReason);
        Assert.False(annulled.IsManualCancellation);
        Assert.NotNull(annulled.CancelledAtUtc);

        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);

        var receipts = await LoadReceiptsAsync(factory.Services, chargeId);
        Assert.Equal(2, receipts.Count);
        var reissued = Assert.Single(receipts, r => r.Status == ReceiptStatus.Issued);
        Assert.Equal("2027-0002", reissued.Number);
        Assert.False(reissued.IsManualCancellation);
    }

    [Fact]
    public async Task StillFullyPaidAfterRemovingOverpayment_KeepsReceipt()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);
        var extra = await RecordPaymentAsync(
            factory.Services, chargeId, 10, PaymentMethod.Cash, allowOverpayment: true);
        var before = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));

        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.RemovePaymentAsync(extra.Id);
        }

        // Sigue pagada del todo con el otro pago: el recibo no se anula.
        var after = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(before.Number, after.Number);
        Assert.Equal(ReceiptStatus.Issued, after.Status);
    }

    [Fact]
    public async Task ManualCancel_BlocksAutoReissue_UntilChargeStopsBeingPaid()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        var payment = await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);
        var first = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));

        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            await receipts.CancelAsync(new ReceiptCancelCommand(first.Id, "Importe duplicado"));
        }

        var cancelled = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(ReceiptStatus.Cancelled, cancelled.Status);
        Assert.Equal("Importe duplicado", cancelled.CancelReason);
        Assert.True(cancelled.IsManualCancellation);
        Assert.True(cancelled.BlocksAutoReissue);

        // Otro pago a mano (de más) no lo reemite solo.
        var extra = await RecordPaymentAsync(
            factory.Services, chargeId, 5, PaymentMethod.Cash, allowOverpayment: true);
        Assert.DoesNotContain(
            await LoadReceiptsAsync(factory.Services, chargeId),
            r => r.Status == ReceiptStatus.Issued);

        // Al quitar los pagos del todo y volver a pagar, sale otro nuevo.
        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await charges.RemovePaymentAsync(extra.Id);
            await charges.RemovePaymentAsync(payment.Id);
        }

        // Al dejar de estar pagada la cuota se limita la marca de bloqueo,
        // pero la anulación manual no pasa a figurar como automática.
        var afterRemoval = Assert.Single(
            await LoadReceiptsAsync(factory.Services, chargeId), r => r.Id == first.Id);
        Assert.False(afterRemoval.BlocksAutoReissue);
        Assert.True(afterRemoval.IsManualCancellation);

        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            var info = await receipts.GetByIdAsync(first.Id);
            Assert.NotNull(info);
            Assert.True(info.IsManualCancellation);
        }

        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);
        var reissued = Assert.Single(
            await LoadReceiptsAsync(factory.Services, chargeId),
            r => r.Status == ReceiptStatus.Issued);
        Assert.Equal("2027-0002", reissued.Number);
        var oldAfterReissue = Assert.Single(
            await LoadReceiptsAsync(factory.Services, chargeId), r => r.Id == first.Id);
        Assert.True(oldAfterReissue.IsManualCancellation);
    }

    [Fact]
    public async Task BankConfirmation_EmitsAndUndoAnnuls()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5,
            firstName: "Marta", lastName: "Puig Soler");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 60m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using (var scope = factory.Services.CreateScope())
        {
            var reconciliation = scope.ServiceProvider
                .GetRequiredService<IPaymentReconciliationService>();
            await reconciliation.ConfirmAsync(
                transactionId, memberId, [chargeId], learnAlias: false, treasurerId);
        }

        var issued = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(ReceiptStatus.Issued, issued.Status);
        Assert.Equal(PaymentMethod.BankTransfer, issued.PaymentMethod);

        using (var scope = factory.Services.CreateScope())
        {
            var reconciliation = scope.ServiceProvider
                .GetRequiredService<IPaymentReconciliationService>();
            await reconciliation.UndoAsync(transactionId);
        }

        var annulled = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(issued.Number, annulled.Number);
        Assert.Equal(ReceiptStatus.Cancelled, annulled.Status);
        Assert.Equal(ReceiptCancelReasons.PaymentRemoved, annulled.CancelReason);
    }

    [Fact]
    public async Task CashPayment_EmitsAndDeletingEntryAnnuls()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);

        using (var scope = factory.Services.CreateScope())
        {
            var recurring = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
        }

        var april = new DateOnly(2027, 4, 1);
        var charge = await CashTestHelper.LoadMonthlyChargeAsync(factory.Services, memberId, april);

        CashEntry entry;
        using (var scope = factory.Services.CreateScope())
        {
            var cash = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            var entries = await cash.RecordFeeCashPaymentAsync(
                memberId, april, 30, new DateOnly(2027, 4, 5), accountId, memberId);
            entry = Assert.Single(entries);
        }

        var issued = Assert.Single(await LoadReceiptsAsync(factory.Services, charge.Id));
        Assert.Equal(ReceiptStatus.Issued, issued.Status);
        Assert.Equal(PaymentMethod.Cash, issued.PaymentMethod);

        using (var scope = factory.Services.CreateScope())
        {
            var cash = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            await cash.DeleteEntryAsync(entry.Id);
        }

        var annulled = Assert.Single(await LoadReceiptsAsync(factory.Services, charge.Id));
        Assert.Equal(issued.Number, annulled.Number);
        Assert.Equal(ReceiptStatus.Cancelled, annulled.Status);
        Assert.Equal(ReceiptCancelReasons.PaymentRemoved, annulled.CancelReason);
    }

    [Fact]
    public async Task EmitPending_IssuesReceiptsForLegacyPaidCharges_AndIsIdempotent()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var paidChargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        var partialChargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);

        // Pagos «de antes»: escritos directos en la base, sin pasar por el
        // servicio, como las cuotas pagadas antes de esta tarea.
        await SeedLegacyPaymentAsync(factory.Services, paidChargeId, 60);
        await SeedLegacyPaymentAsync(factory.Services, partialChargeId, 20);
        Assert.Empty(await LoadReceiptsAsync(factory.Services, paidChargeId));

        int emitted;
        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            emitted = await receipts.EmitPendingAsync();
        }

        Assert.Equal(1, emitted);
        Assert.Equal(
            "2027-0001",
            Assert.Single(await LoadReceiptsAsync(factory.Services, paidChargeId)).Number);
        Assert.Empty(await LoadReceiptsAsync(factory.Services, partialChargeId));

        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            Assert.Equal(0, await receipts.EmitPendingAsync());
        }
    }

    [Fact]
    public async Task EmitPending_ReissuesAfterManualCancel()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);
        var first = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));

        using (var scope = factory.Services.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            await receipts.CancelAsync(new ReceiptCancelCommand(first.Id, "Errata"));
            Assert.Equal(1, await receipts.EmitPendingAsync());
        }

        var reissued = Assert.Single(
            await LoadReceiptsAsync(factory.Services, chargeId),
            r => r.Status == ReceiptStatus.Issued);
        Assert.Equal("2027-0002", reissued.Number);
    }

    [Fact]
    // Una cuota pagada no se anula (el pago quedaria colgado): la anulacion
    // se rechaza y el recibo sigue emitido.
    public async Task CancellingPaidCharge_IsRejected_AndKeepsItsReceipt()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);

        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            var ex = await Assert.ThrowsAsync<FeeValidationException>(
                () => charges.CancelAsync(chargeId, "Cuota duplicada"));
            Assert.Equal(FeeRuleCode.ChargeHasPayments, ex.Code);
        }

        var receipt = Assert.Single(await LoadReceiptsAsync(factory.Services, chargeId));
        Assert.Equal(ReceiptStatus.Issued, receipt.Status);
    }

    [Fact]
    public async Task ChargeQuery_AttachesCurrentReceipt()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "soci@example.org", number: 3);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var chargeId = await CreateChargeAsync(factory.Services, memberId, feeTypeId, 60);
        await RecordPaymentAsync(factory.Services, chargeId, 60, PaymentMethod.Cash);

        using var scope = factory.Services.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<IFeeChargeQueryService>();
        var item = await query.GetChargeAsync(chargeId);

        Assert.NotNull(item);
        Assert.NotNull(item.Receipt);
        Assert.Equal("2027-0001", item.Receipt.Number);
        Assert.Equal(ReceiptStatus.Issued, item.Receipt.Status);
    }

    private static async Task<int> CreateChargeAsync(
        IServiceProvider services, int memberId, int feeTypeId, decimal amount)
    {
        using var scope = services.CreateScope();
        var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        var charge = await charges.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), "Cuota anual 2027");
        return charge.Id;
    }

    private static async Task<FeePayment> RecordPaymentAsync(
        IServiceProvider services,
        int chargeId,
        decimal amount,
        PaymentMethod method,
        bool allowOverpayment = false)
    {
        using var scope = services.CreateScope();
        var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        return await charges.RecordPaymentAsync(
            chargeId, amount, new DateOnly(2027, 4, 1), method,
            allowOverpayment: allowOverpayment);
    }

    private static async Task<List<Receipt>> LoadReceiptsAsync(IServiceProvider services, int chargeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.Receipts
            .AsNoTracking()
            .Where(r => r.FeeChargeId == chargeId)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    private static async Task SeedLegacyPaymentAsync(
        IServiceProvider services, int chargeId, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.FeePayments.Add(new FeePayment
        {
            FeeChargeId = chargeId,
            Amount = amount,
            PaidOn = new DateOnly(2027, 3, 20),
            Method = PaymentMethod.BankTransfer,
            RecordedAtUtc = new DateTime(2027, 3, 20, 10, 0, 0, DateTimeKind.Utc),
        });
        await db.SaveChangesAsync();
    }
}

// El PDF se genera en el servidor y empieza por %PDF, con y sin logo y
// también anulado. Al no depender de fuentes del sistema, esto mismo
// vale en la imagen Docker (Linux sin fuentes).
public sealed class ReceiptPdfGeneratorTests
{
    [Fact]
    public void Generate_ProducesPdf()
    {
        var bytes = new ReceiptPdfGenerator().Generate(Document(logo: null, cancelled: false));

        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public void Generate_WithLogoAndCancelled_ProducesPdf()
    {
        var bytes = new ReceiptPdfGenerator().Generate(Document(PngOnePixel(), cancelled: true));

        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    private static ReceiptDocumentInput Document(byte[]? logo, bool cancelled) =>
        new(
            "Recibo nº 2027-0001",
            cancelled ? "ANULADO" : null,
            cancelled ? "Anulado el 05/04/2027: pago deshecho" : null,
            [
                new("Entidad", "Asociación Inventada (B12345678)"),
                new("Socio", "Marta Puig Soler (5)"),
                new("Concepto", "Cuota anual 2027"),
                new("Periodo", "marzo 2027"),
                new("Importe", "60,00 €"),
            ],
            "Pagos",
            "Fecha",
            "Método",
            "Importe",
            [new("20/03/2027", "Transferencia", "60,00 €")],
            "Total",
            "60,00 €",
            "Fecha de emisión",
            "01/04/2027",
            "Este recibo es un justificante del pago realizado; no es una factura.",
            logo);

    // PNG de 1×1 inventado (firma y un píxel transparente).
    private static byte[] PngOnePixel() =>
        Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8Xw8AAwMCAO+ip1sAAAAASUVORK5CYII=");
}
