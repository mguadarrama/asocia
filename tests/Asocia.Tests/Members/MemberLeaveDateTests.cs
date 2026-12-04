using System.Net;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Ver y corregir la fecha de baja: columna del listado, orden, pagina
// EditLeave, historial y meses de cuota que se anulan o se generan.
public sealed class MemberLeaveDateTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Task<int> SeedSecretaryAsync(AsociaWebFactory factory, int number = 1) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: $"secretaria{number}@example.org", firstName: "Secretaria",
            lastName: "Junta", number: number, roles: AppRole.Secretary);

    private static Task<int> SeedLeftMemberAsync(
        AsociaWebFactory factory,
        int number,
        string firstName,
        DateOnly joinedOn,
        DateOnly leftOn,
        LeaveReason reason = LeaveReason.Voluntary) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: $"socia{number}@example.org", firstName: firstName,
            lastName: "Baixa Cas", number: number, joinedOn: joinedOn, leftOn: leftOn, leaveReason: reason);

    [Fact]
    public async Task UpdateLeaveAsync_DateBeforeJoined_ThrowsLeftBeforeJoined()
    {
        using var factory = CreateFactory();
        factory.CreateClient();
        var memberId = await SeedLeftMemberAsync(
            factory, 151, "Joan", new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10));

        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => registry.UpdateLeaveAsync(memberId, new DateOnly(2027, 1, 9), LeaveReason.Voluntary));

        Assert.Contains(
            ex.Violations,
            v => v.Field == nameof(Member.LeftOn) && v.Code == MemberRuleCode.LeftBeforeJoined);
    }

    [Fact]
    public async Task UpdateLeaveAsync_ActiveMember_ThrowsAlreadyActive()
    {
        using var factory = CreateFactory();
        factory.CreateClient();
        var activeId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "actiu@example.org", firstName: "Actiu", lastName: "Corrent", number: 150);

        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => registry.UpdateLeaveAsync(activeId, new DateOnly(2027, 3, 15), LeaveReason.Voluntary));

        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.AlreadyActive);
    }

    // --- Cuotas mensuales ------------------------------------------------

    [Fact]
    public async Task AdvancingLeave_CancelsUnpaidLaterMonths_AndEnsureDoesNotRecreateThem()
    {
        using var factory = CreateFactory();
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory, amount: 150);
        var memberId = await SeedMonthlyMemberAsync(
            factory, number: 160, feeTypeId: feeTypeId,
            joinedOn: new DateOnly(2027, 1, 10), leftOn: new DateOnly(2027, 4, 30));

        await EnsureChargesAsync(factory, new DateOnly(2027, 4, 1));
        await UpdateLeaveAsync(factory, memberId, new DateOnly(2027, 2, 15));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var byMonth = await db.FeeCharges
                .Where(c => c.MemberId == memberId)
                .ToDictionaryAsync(c => c.PeriodStart!.Value);

            Assert.Equal(4, byMonth.Count);
            Assert.False(byMonth[new DateOnly(2027, 1, 1)].CancelledAtUtc.HasValue);
            Assert.False(byMonth[new DateOnly(2027, 2, 1)].CancelledAtUtc.HasValue);
            Assert.True(byMonth[new DateOnly(2027, 3, 1)].CancelledAtUtc.HasValue);
            Assert.True(byMonth[new DateOnly(2027, 4, 1)].CancelledAtUtc.HasValue);
            Assert.Equal("Posterior a la baja", byMonth[new DateOnly(2027, 3, 1)].CancelReason);
            Assert.Equal("Posterior a la baja", byMonth[new DateOnly(2027, 4, 1)].CancelReason);
        }

        // EnsureCharges cuenta los anulados como existentes: no los revive.
        var created = await EnsureChargesAsync(factory, new DateOnly(2027, 6, 1));
        Assert.Equal(0, created);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(4, await db.FeeCharges.CountAsync(c => c.MemberId == memberId));
            Assert.Equal(
                2,
                await db.FeeCharges.CountAsync(
                    c => c.MemberId == memberId && c.CancelledAtUtc != null));
        }
    }

    [Fact]
    public async Task DelayingLeave_NextEnsureCreatesTheMissingMonths()
    {
        using var factory = CreateFactory();
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory, amount: 150);
        var memberId = await SeedMonthlyMemberAsync(
            factory, number: 170, feeTypeId: feeTypeId,
            joinedOn: new DateOnly(2027, 1, 10), leftOn: new DateOnly(2027, 2, 15));

        await EnsureChargesAsync(factory, new DateOnly(2027, 4, 1));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                ["2027-01", "2027-02"],
                await db.FeeCharges
                    .Where(c => c.MemberId == memberId)
                    .OrderBy(c => c.PeriodStart)
                    .Select(c => c.Concept)
                    .ToListAsync());
        }

        await UpdateLeaveAsync(factory, memberId, new DateOnly(2027, 4, 20));
        var created = await EnsureChargesAsync(factory, new DateOnly(2027, 4, 1));

        Assert.Equal(2, created);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                ["2027-01", "2027-02", "2027-03", "2027-04"],
                await db.FeeCharges
                    .Where(c => c.MemberId == memberId)
                    .OrderBy(c => c.PeriodStart)
                    .Select(c => c.Concept)
                    .ToListAsync());
        }
    }

    [Fact]
    public async Task AdvancingLeave_KeepsMonthsWithAnyPayment()
    {
        using var factory = CreateFactory();
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory, amount: 150);
        var memberId = await SeedMonthlyMemberAsync(
            factory, number: 180, feeTypeId: feeTypeId,
            joinedOn: new DateOnly(2027, 1, 10), leftOn: new DateOnly(2027, 4, 30));

        await EnsureChargesAsync(factory, new DateOnly(2027, 4, 1));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var charges = scope.ServiceProvider.GetRequiredService<IFeeChargeService>();
            var march = await db.FeeCharges.SingleAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 3, 1));
            await charges.RecordPaymentAsync(march.Id, 60, new DateOnly(2027, 3, 5), PaymentMethod.Cash);
        }

        await UpdateLeaveAsync(factory, memberId, new DateOnly(2027, 2, 15));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var march = await db.FeeCharges.SingleAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 3, 1));
            var april = await db.FeeCharges.SingleAsync(
                c => c.MemberId == memberId && c.PeriodStart == new DateOnly(2027, 4, 1));

            Assert.Null(march.CancelledAtUtc);
            Assert.NotNull(april.CancelledAtUtc);
            Assert.Equal(1, await db.FeePayments.CountAsync(p => p.FeeChargeId == march.Id));
        }
    }

    // --- Ayudas ----------------------------------------------------------

    private static async Task<int> SeedMonthlyFeeTypeAsync(AsociaWebFactory factory, decimal amount)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<int> SeedMonthlyMemberAsync(
        AsociaWebFactory factory,
        int number,
        int feeTypeId,
        DateOnly joinedOn,
        DateOnly leftOn)
    {
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: $"socia{number}@example.org", firstName: "Joan",
            lastName: "Baixa Cas", number: number, joinedOn: joinedOn, leftOn: leftOn,
            leaveReason: LeaveReason.Voluntary);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(memberId))!;
        member.RecurringFeeTypeId = feeTypeId;
        await db.SaveChangesAsync();
        return memberId;
    }

    private static async Task<int> EnsureChargesAsync(AsociaWebFactory factory, DateOnly today)
    {
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IRecurringFeeService>();
        return await service.EnsureChargesAsync(today);
    }

    private static async Task UpdateLeaveAsync(AsociaWebFactory factory, int memberId, DateOnly leftOn)
    {
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        await registry.UpdateLeaveAsync(memberId, leftOn, LeaveReason.Voluntary);
    }
}
