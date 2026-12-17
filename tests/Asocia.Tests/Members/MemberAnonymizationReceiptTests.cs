using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// RGPD en los recibos: la copia del socio que guardan (nombre, NIF y el
// motivo libre de anulación) se limpia al anonimizar, como el resto de
// copias de la aplicación. Número, importe, periodo, fechas, forma de
// pago, estado y datos de la entidad se conservan. Es la única
// excepción a «la copia del recibo no cambia». Datos inventados.
public sealed class MemberAnonymizationReceiptTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Anonymize_CleansReceiptCopies_AndKeepsAccounting()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var (memberId, adminId) = await SeedAsync(factory);

        int issuedReceiptId;
        int cancelledReceiptId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            var feeTypeId = await db.FeeTypes.Select(t => t.Id).SingleAsync();

            var firstCharge = await charges.CreateSingleAsync(
                memberId, feeTypeId, 60, new DateOnly(2027, 3, 31), "Cuota anual 2027");
            await charges.RecordPaymentAsync(
                firstCharge.Id, 60, new DateOnly(2027, 3, 20), PaymentMethod.Cash);

            var secondCharge = await charges.CreateSingleAsync(
                memberId, feeTypeId, 45, new DateOnly(2027, 3, 31), "Derrama inventada");
            await charges.RecordPaymentAsync(
                secondCharge.Id, 45, new DateOnly(2027, 3, 21), PaymentMethod.BankTransfer);

            var receipts = await db.Receipts.AsNoTracking()
                .OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(2, receipts.Count);
            Assert.All(receipts, r =>
            {
                Assert.Equal("Jordi Vila Roca", r.MemberName);
                Assert.Equal("00000000T", r.MemberNationalId);
            });

            issuedReceiptId = receipts[0].Id;
            cancelledReceiptId = receipts[1].Id;

            var receiptService = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            await receiptService.CancelAsync(new ReceiptCancelCommand(
                cancelledReceiptId, "Anulado por Jordi Vila Roca, que pagó dos veces"));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(memberId, adminId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var receipts = await db.Receipts.AsNoTracking()
                .OrderBy(r => r.Id).ToListAsync();
            Assert.Equal(2, receipts.Count);

            foreach (var receipt in receipts)
            {
                Assert.Equal("Exsocio nº 901", receipt.MemberName);
                Assert.Null(receipt.MemberNationalId);
                Assert.Null(receipt.CancelReason);
                // Se conserva la contabilidad del recibo.
                Assert.Equal(901, receipt.MemberNumber);
                Assert.Equal(60, receipts[0].Amount);
            }

            Assert.Equal(45, receipts[1].Amount);
            Assert.Equal(ReceiptStatus.Issued, receipts[0].Status);
            Assert.Equal(ReceiptStatus.Cancelled, receipts[1].Status);
            // La anulación manual se conserva aunque se haya borrado su
            // motivo libre.
            Assert.False(receipts[0].IsManualCancellation);
            Assert.True(receipts[1].IsManualCancellation);
            Assert.Equal("2027-0001", receipts[0].Number);
            Assert.Equal("2027-0002", receipts[1].Number);
            Assert.NotEqual("", receipts[0].EntityName);

            // El PDF de un recibo anonimizado se genera sin fallar aunque
            // no haya NIF del socio.
            var receiptService = scope.ServiceProvider.GetRequiredService<IReceiptService>();
            var details = await receiptService.GetDetailsAsync(issuedReceiptId);
            Assert.NotNull(details);
            Assert.Null(details.MemberTaxId);
            Assert.Equal("Exsocio nº 901", details.MemberName);

            var bytes = new ReceiptPdfGenerator().Generate(new ReceiptDocumentInput(
                $"Recibo nº {details.Number}",
                null,
                null,
                [
                    new("Entidad", details.EntityName),
                    new("Socio", details.MemberName),
                    new("Concepto", details.Concept),
                ],
                "Pagos",
                "Fecha",
                "Método",
                "Importe",
                [new("20/03/2027", "Efectivo", "60,00 €")],
                "Total",
                "60,00 €",
                "Fecha de emisión",
                "01/04/2027",
                "Justificante de pago.",
                details.LogoImage));
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
    }

    private static async Task<(int MemberId, int AdminId)> SeedAsync(AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var admin = TestData.Member(email: "admin@example.org", firstName: "Ada", lastName: "Ministra");
        admin.MemberNumber = 900;
        var member = TestData.Member(
            email: "baixa@example.org",
            firstName: "Jordi",
            lastName: "Vila Roca",
            joinedOn: today.AddYears(-10));
        member.MemberNumber = 901;
        member.NationalId = "00000000T";
        // Fuera del plazo de conservación configurado abajo (5 años).
        member.LeftOn = today.AddYears(-6);

        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();

        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
            await db.SaveChangesAsync();
        }

        settings.AnonymizeAfterYears = 5;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();

        db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
        db.FeeTypes.Add(TestData.FeeType(name: "Cuota inventada"));
        await db.SaveChangesAsync();

        return (member.Id, admin.Id);
    }
}
