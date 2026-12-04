using Asocia.Core.Banking;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Banking;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Charges;

// Deshacer una conciliación desde el detalle de una cuota: si el ingreso pagó
// varias deudas del mismo socio, todas vuelven a quedar pendientes. Datos
// inventados.
public sealed class UndoReconciliationFromChargeTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task UndoFromChargeDetail_RestoresBothCharges()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 1, roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5,
            firstName: "Marta", lastName: "Puig Soler");
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);
        var firstChargeId = await CreateChargeAsync(
            factory.Services, memberId, feeTypeId, 60, "Cuota de material");
        var secondChargeId = await CreateChargeAsync(
            factory.Services, memberId, feeTypeId, 60, "Cuota de actividades");
        var accountId = await BankingPagesHelper.SeedAccountAsync(factory.Services);
        var transactionId = await BankingPagesHelper.SeedTransactionAsync(
            factory.Services, accountId, 120m, movement: "TRANSF AL SEU FAVOR",
            details: "MARTA PUIG SOLER", bookingDate: new DateOnly(2027, 2, 20));

        using (var scope = factory.Services.CreateScope())
        {
            var reconciliation = scope.ServiceProvider
                .GetRequiredService<IPaymentReconciliationService>();
            await reconciliation.ConfirmAsync(
                transactionId, memberId, [firstChargeId, secondChargeId],
                learnAlias: false, treasurerId);
        }

        Assert.Equal(0, await PendingAsync(factory.Services, firstChargeId));
        Assert.Equal(0, await PendingAsync(factory.Services, secondChargeId));

        // El botón «Deshacer» de la ficha de la cuota pide el movimiento que
        // generó el pago y se lo pasa a la conciliación.
        int? undoTransactionId;
        using (var scope = factory.Services.CreateScope())
        {
            var query = scope.ServiceProvider.GetRequiredService<IFeeChargeQueryService>();
            var detail = await query.GetChargeAsync(firstChargeId);
            Assert.NotNull(detail);
            var payment = Assert.Single(detail.Payments);
            undoTransactionId = await query.GetPaymentBankTransactionIdAsync(payment.Id);
        }

        Assert.Equal(transactionId, undoTransactionId);

        using (var scope = factory.Services.CreateScope())
        {
            var reconciliation = scope.ServiceProvider
                .GetRequiredService<IPaymentReconciliationService>();
            await reconciliation.UndoAsync(undoTransactionId!.Value);
        }

        Assert.Equal(60, await PendingAsync(factory.Services, firstChargeId));
        Assert.Equal(60, await PendingAsync(factory.Services, secondChargeId));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync());
            var transaction = await db.BankTransactions
                .AsNoTracking()
                .SingleAsync(t => t.Id == transactionId);
            Assert.Equal(BankTransactionStatus.Unreviewed, transaction.Status);
            Assert.Null(transaction.ReviewedByMemberId);
        }
    }

    private static async Task<int> CreateChargeAsync(
        IServiceProvider services,
        int memberId,
        int feeTypeId,
        decimal amount,
        string concept)
    {
        using var scope = services.CreateScope();
        var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
        var charge = await charges.CreateSingleAsync(
            memberId, feeTypeId, amount, new DateOnly(2027, 3, 31), concept);
        return charge.Id;
    }

    private static async Task<decimal> PendingAsync(IServiceProvider services, int chargeId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var charge = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Payments)
            .SingleAsync(c => c.Id == chargeId);
        return charge.Amount - charge.Payments.Sum(p => p.Amount);
    }
}
