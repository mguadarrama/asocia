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

    // --- Listado ---------------------------------------------------------

    [Fact]
    public async Task Index_ShowsLeaveColumn_OnlyWithLeftAndAllFilters()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 90);
        await SeedLeftMemberAsync(
            factory, 91, "Joan", new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10));
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "actiu@example.org", firstName: "Actiu", lastName: "Corrent", number: 92);

        var active = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members");
        var left = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=left");
        var all = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=all");
        var never = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=never");
        var noEmail = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=noemail");

        Assert.DoesNotContain("<th>Baja</th>", active, StringComparison.Ordinal);
        Assert.DoesNotContain("<th>Baja</th>", never, StringComparison.Ordinal);
        Assert.DoesNotContain("<th>Baja</th>", noEmail, StringComparison.Ordinal);
        Assert.Contains("<th>Baja</th>", left, StringComparison.Ordinal);
        Assert.Contains("<th>Baja</th>", all, StringComparison.Ordinal);

        // La columna va justo antes de Acciones.
        var leave = left.IndexOf("<th>Baja</th>", StringComparison.Ordinal);
        var actions = left.IndexOf("<th>Acciones</th>", StringComparison.Ordinal);
        Assert.True(leave >= 0 && actions > leave, "La columna Baja tiene que ir antes de Acciones.");

        // Con «Todos» el socio activo deja la celda vacia.
        Assert.Contains("Baixa Cas", all, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Index_LeftFilter_OrdersByLeaveDate_MostRecentFirst()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 100);
        var january = await SeedLeftMemberAsync(
            factory, 101, "Gener", new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 10));
        var march = await SeedLeftMemberAsync(
            factory, 102, "Marc", new DateOnly(2026, 12, 1), new DateOnly(2027, 3, 5));
        var february = await SeedLeftMemberAsync(
            factory, 103, "Febrer", new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 1));

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=left");

        var marchAt = html.IndexOf($"/Members/Details/{march}", StringComparison.Ordinal);
        var februaryAt = html.IndexOf($"/Members/Details/{february}", StringComparison.Ordinal);
        var januaryAt = html.IndexOf($"/Members/Details/{january}", StringComparison.Ordinal);
        Assert.True(
            marchAt >= 0 && februaryAt > marchAt && januaryAt > februaryAt,
            "Con el filtro «De baja» la fecha de baja manda, de la mas reciente a la mas antigua.");
    }

    // --- EditLeave -------------------------------------------------------

    [Fact]
    public async Task EditLeave_ChangesDateAndReason_AndAddsHistory()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 110);
        var memberId = await SeedLeftMemberAsync(
            factory, 111, "Joan", new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10));

        var details = await MembersTestHelper.GetStringAsync(
            client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("Cambiar baja", details, StringComparison.Ordinal);

        var form = await MembersTestHelper.GetStringAsync(
            client, secretaryId, $"/Members/EditLeave/{memberId}");
        Assert.Contains("value=\"10/02/2027\"", form, StringComparison.Ordinal);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/EditLeave/{memberId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = "2027-03-15",
                ["LeaveReason"] = nameof(LeaveReason.UnpaidFees),
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(memberId))!;
        Assert.Equal(new DateOnly(2027, 3, 15), member.LeftOn);
        Assert.Equal(LeaveReason.UnpaidFees, member.LeaveReason);

        var entry = await db.MemberHistoryEntries
            .Where(h => h.MemberId == memberId && h.Kind == MemberHistoryKind.LeaveUpdated)
            .SingleAsync();
        Assert.Contains("2027-02-10", entry.Details, StringComparison.Ordinal);
        Assert.Contains("2027-03-15", entry.Details, StringComparison.Ordinal);
        Assert.Contains("UnpaidFees", entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Details_ShowsHistoryDatesInTheAppFormat_NotInIso()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 195);
        var memberId = await SeedLeftMemberAsync(
            factory, 196, "Joan", new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10));

        await UpdateLeaveAsync(factory, memberId, new DateOnly(2027, 3, 15));

        var details = await MembersTestHelper.GetStringAsync(
            client, secretaryId, $"/Members/Details/{memberId}");

        // El historial sigue guardando ISO, pero la ficha lo enseña como el
        // resto de fechas de la aplicacion.
        Assert.Contains("10/02/2027", details, StringComparison.Ordinal);
        Assert.Contains("15/03/2027", details, StringComparison.Ordinal);
        Assert.DoesNotContain("2027-02-10", details, StringComparison.Ordinal);
        Assert.DoesNotContain("2027-03-15", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditLeave_DateBeforeJoined_IsRejected()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 120);
        var memberId = await SeedLeftMemberAsync(
            factory, 121, "Joan", new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10));

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/EditLeave/{memberId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = "2027-01-09",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no puede ser anterior", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(new DateOnly(2027, 2, 10), (await db.Members.FindAsync(memberId))!.LeftOn);
        Assert.False(await db.MemberHistoryEntries.AnyAsync(
            h => h.MemberId == memberId && h.Kind == MemberHistoryKind.LeaveUpdated));
    }

    [Fact]
    public async Task EditLeave_ActiveMember_IsNotFound()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 130);
        var activeId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "actiu@example.org", firstName: "Actiu", lastName: "Corrent", number: 131);

        var get = await MembersTestHelper.SendAsync(
            client, HttpMethod.Get, $"/Members/EditLeave/{activeId}", secretaryId);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);

        // No hay formulario del que sacar el token (la pagina no existe),
        // asi que se usa el de la portada.
        var home = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Index");
        var token = MembersTestHelper.ExtractAntiforgeryToken(home);
        var post = MembersTestHelper.Authed(
            HttpMethod.Post, $"/Members/EditLeave/{activeId}", secretaryId);
        post.Content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["LeftOn"] = "2027-03-15",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
                ["__RequestVerificationToken"] = token,
            });
        var response = await client.SendAsync(post);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task EditLeave_RequiresSecretary_AndAntiforgery()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 140);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tesorero@example.org", firstName: "Tresorer",
            lastName: "Junta", number: 141, roles: AppRole.Treasurer);
        var memberId = await SeedLeftMemberAsync(
            factory, 142, "Joan", new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 10));

        // Sin antiforgery se rechaza (400).
        var noToken = await client.SendAsync(
            MembersTestHelper.Authed(HttpMethod.Post, $"/Members/EditLeave/{memberId}", secretaryId));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);

        // El tesorero no puede entrar (403), ni siquiera con token.
        var treasurerGet = await MembersTestHelper.SendAsync(
            client, HttpMethod.Get, $"/Members/EditLeave/{memberId}", treasurerId);
        Assert.Equal(HttpStatusCode.Forbidden, treasurerGet.StatusCode);

        var treasurerHome = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");
        var treasurerToken = MembersTestHelper.ExtractAntiforgeryToken(treasurerHome);
        var forbiddenPost = MembersTestHelper.Authed(
            HttpMethod.Post, $"/Members/EditLeave/{memberId}", treasurerId);
        forbiddenPost.Content = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["LeftOn"] = "2027-03-15",
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
                ["__RequestVerificationToken"] = treasurerToken,
            });
        var forbidden = await client.SendAsync(forbiddenPost);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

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
