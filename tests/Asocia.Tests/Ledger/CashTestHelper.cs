using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Ledger;

// Datos inventados y ayudas para los tests de la caja de efectivo. Propio de
// esta carpeta: tests/*/Support no se toca.
public static class CashTestHelper
{
    public static async Task<int> SeedCashAccountAsync(
        IServiceProvider services,
        string name = "Caja",
        decimal openingBalance = 100,
        DateOnly? openingDate = null,
        bool isActive = true)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var account = new CashAccount
        {
            Name = name,
            OpeningBalance = openingBalance,
            OpeningDate = openingDate ?? new DateOnly(2027, 1, 1),
            IsActive = isActive,
        };
        db.CashAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.Id;
    }

    // Socio con cuota mensual de importe fijo, sin cargos generados.
    public static async Task<int> SeedMonthlyMemberAsync(
        IServiceProvider services,
        decimal amount = 30,
        DateOnly? joinedOn = null)
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(
            services,
            email: "socia.caja@example.org",
            number: 7,
            joinedOn: joinedOn ?? new DateOnly(2027, 1, 10),
            roles: AppRole.Treasurer);

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual caja",
            kind: FeeKind.Periodic,
            period: FeePeriod.Monthly,
            defaultAmount: amount);
        feeType.DueDay = 10;
        feeType.EarlyPaymentDays = 0;
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeType.Id;
        await db.SaveChangesAsync();
        return memberId;
    }

    public static async Task<List<CashEntry>> LoadEntriesAsync(
        IServiceProvider services, int cashAccountId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.CashEntries
            .Where(e => e.CashAccountId == cashAccountId)
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Id)
            .ToListAsync();
    }

    public static async Task<FeeCharge> LoadMonthlyChargeAsync(
        IServiceProvider services, int memberId, DateOnly month)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeCharges
            .Include(c => c.Payments)
            .SingleAsync(c => c.MemberId == memberId && c.PeriodStart == month);
    }

    public static async Task<FeePayment?> LoadPaymentAsync(
        IServiceProvider services, int paymentId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeePayments.FirstOrDefaultAsync(p => p.Id == paymentId);
    }
}
