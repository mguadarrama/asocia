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

    // La página de la caja enseña el error traducido y no guarda nada.
    [Fact]
    public async Task CashPage_FeePaymentWithFractionsOfCent_ShowsError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            memberId,
            "/Ledger/Cash?handler=RecordFeePayment",
            new Dictionary<string, string?>
            {
                ["cashAccountId"] = accountId.ToString(),
                ["memberId"] = memberId.ToString(),
                ["chosenMonth"] = "2027-04-01",
                ["amountText"] = "0,004",
                ["date"] = "2027-04-05",
            },
            getUrl: $"/Ledger/Cash?cashAccountId={accountId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await MembersTestHelper.GetStringAsync(
            client, memberId, $"/Ledger/Cash?cashAccountId={accountId}");
        Assert.Contains("máximo 2 decimales", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(0, await db.CashEntries.CountAsync());
        Assert.Equal(0, await db.FeePayments.CountAsync());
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

    // Un mes posterior a la baja no se puede cobrar en efectivo: se enseña
    // el error traducido y no se crea el cargo.
    [Fact]
    public async Task CashPage_MonthAfterLeave_ShowsTranslatedError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = NewClient(factory);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(factory.Services, amount: 30);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera.caja@example.org", number: 1,
            roles: Core.Members.AppRole.Treasurer);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.LeftOn = new DateOnly(2027, 3, 15);
            member.LeaveReason = Core.Members.LeaveReason.Voluntary;
            await db.SaveChangesAsync();
        }

        var response = await ChargesTestHelper.PostFormAsync(
            client,
            treasurerId,
            "/Ledger/Cash?handler=RecordFeePayment",
            new Dictionary<string, string?>
            {
                ["cashAccountId"] = accountId.ToString(),
                ["memberId"] = memberId.ToString(),
                ["chosenMonth"] = "2027-04-01",
                ["amountText"] = "30",
                ["date"] = "2027-04-05",
            },
            getUrl: $"/Ledger/Cash?cashAccountId={accountId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await MembersTestHelper.GetStringAsync(
            client, treasurerId, $"/Ledger/Cash?cashAccountId={accountId}");
        Assert.Contains("periodo de alta", html, StringComparison.Ordinal);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.CashEntries.CountAsync());
            Assert.Equal(0, await db.FeeCharges.CountAsync());
        }
    }

    // A las 22:30 UTC del 30 de junio en Madrid ya es 1 de julio: el
    // formulario de la caja propone la fecha local, no la UTC.
    [Fact]
    public async Task CashPage_ProposesLocalDate()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.Time.SetUtcNow(new DateTimeOffset(2026, 6, 30, 22, 30, 0, TimeSpan.Zero));
        var client = NewClient(factory);
        var accountId = await CashTestHelper.SeedCashAccountAsync(factory.Services);
        var memberId = await CashTestHelper.SeedMonthlyMemberAsync(
            factory.Services, amount: 30, joinedOn: new DateOnly(2026, 1, 10));

        var html = await MembersTestHelper.GetStringAsync(
            client, memberId, $"/Ledger/Cash?cashAccountId={accountId}");

        Assert.Contains("value=\"01/07/2026\"", html, StringComparison.Ordinal);
    }

    private static HttpClient NewClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
        });
}
