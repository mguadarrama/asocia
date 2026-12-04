using System.Net;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Fees.Charges;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Importes de tesorería con céntimos y fechas de negocio en la zona horaria
// de la asociación.
public sealed class TreasuryMoneyAndTimeTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // Un cobro en efectivo de 0,004 € no puede guardar un pago de 0,00 €.
    [Fact]
    public async Task CashFeePayment_WithFractionsOfCent_IsRejected()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);

        using (var scope = factory.Services.CreateScope())
        {
            var cashBook = scope.ServiceProvider.GetRequiredService<ICashBookService>();
            await Assert.ThrowsAsync<ArgumentException>(() => cashBook.RecordFeeCashPaymentAsync(
                memberId,
                new DateOnly(2027, 4, 1),
                0.004m,
                new DateOnly(2027, 4, 5),
                accountId,
                memberId));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.CashEntries.CountAsync());
            Assert.Equal(0, await db.FeePayments.CountAsync());
            Assert.Equal(0, await db.FeeCharges.CountAsync());
        }
    }
    // Un pago a mano de 0,004 € también se rechaza en el servicio.
    [Fact]
    public async Task RecordPayment_WithFractionsOfCent_IsRejected()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 5);
        var feeTypeId = await ChargesTestHelper.SeedFeeTypeAsync(factory.Services);

        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            await Assert.ThrowsAsync<ArgumentException>(() => charges.CreateSingleAsync(
                memberId, feeTypeId, 0.004m, new DateOnly(2027, 4, 1), "Cuota inventada"));
        }

        int chargeId;
        using (var scope = factory.Services.CreateScope())
        {
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            var charge = await charges.CreateSingleAsync(
                memberId, feeTypeId, 60m, new DateOnly(2027, 4, 1), "Cuota inventada");
            chargeId = charge.Id;
            await Assert.ThrowsAsync<ArgumentException>(() => charges.RecordPaymentAsync(
                chargeId, 0.004m, new DateOnly(2027, 4, 2), PaymentMethod.Cash));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.FeePayments.CountAsync(p => p.FeeChargeId == chargeId));
        }
    }
}
