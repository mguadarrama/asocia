using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Cuota mensual en la ficha del socio: formulario, ficha y meses generados.
public sealed class RecurringFeeMemberTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    // El alta con cuota mensual la guarda y genera sus meses con el importe
    // propio (acepta la coma como separador decimal).
    [Fact]
    public async Task CreatePost_WithMonthlyFee_AssignsAndGenerates()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 1, roles: AppRole.Secretary);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, amount: 150);

        var create = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members/Create");
        Assert.Contains("Cuota mensual", create, StringComparison.Ordinal);
        Assert.Contains("Sin cuota", create, StringComparison.Ordinal);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            new Dictionary<string, string?>
            {
                ["Input.MemberNumber"] = "5",
                ["Input.FirstName"] = "Marta",
                ["Input.LastName"] = "Puig Soler",
                ["Input.Email"] = "marta@example.org",
                ["Input.JoinedOn"] = "2027-01-10",
                ["Input.RecurringFeeTypeId"] = feeTypeId.ToString(),
                ["Input.RecurringFeeAmountText"] = "120,00",
                ["Input.SendInvitation"] = "false",
            });

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.MemberNumber == 5);
            Assert.Equal(feeTypeId, member.RecurringFeeTypeId);
            Assert.Equal(120, member.RecurringFeeAmount);

            var amounts = await db.FeeCharges
                .Where(c => c.MemberId == member.Id)
                .OrderBy(c => c.PeriodStart)
                .Select(c => c.Amount)
                .ToListAsync();
            Assert.Equal([120, 120, 120, 120, 120], amounts);
        }
    }

    // Sin importe propio se usa el del tipo, y la ayuda lo indica.
    [Fact]
    public async Task CreatePost_WithoutCustomAmount_UsesTypeDefault()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 1, roles: AppRole.Secretary);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, amount: 150);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            new Dictionary<string, string?>
            {
                ["Input.MemberNumber"] = "5",
                ["Input.FirstName"] = "Marta",
                ["Input.LastName"] = "Puig Soler",
                ["Input.Email"] = "marta@example.org",
                ["Input.JoinedOn"] = "2027-01-10",
                ["Input.RecurringFeeTypeId"] = feeTypeId.ToString(),
                ["Input.RecurringFeeAmountText"] = "",
                ["Input.SendInvitation"] = "false",
            });

        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.MemberNumber == 5);
            Assert.Null(member.RecurringFeeAmount);
            Assert.All(
                await db.FeeCharges.Where(c => c.MemberId == member.Id).Select(c => c.Amount).ToListAsync(),
                a => Assert.Equal(150, a));

            var details = await MembersTestHelper.GetStringAsync(
                factory.CreateClient(), secretaryId, $"/Members/Details/{member.Id}");
            Assert.Contains("Cuota mensual", details, StringComparison.Ordinal);
            Assert.Contains("150,00", details, StringComparison.Ordinal);
        }
    }

    // Importe no válido: se muestra el error y no se guarda nada.
    [Fact]
    public async Task CreatePost_InvalidCustomAmount_ShowsError()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 1, roles: AppRole.Secretary);
        var feeTypeId = await SeedMonthlyTypeAsync(factory.Services, amount: 150);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            new Dictionary<string, string?>
            {
                ["Input.MemberNumber"] = "5",
                ["Input.FirstName"] = "Marta",
                ["Input.LastName"] = "Puig Soler",
                ["Input.Email"] = "marta@example.org",
                ["Input.JoinedOn"] = "2027-01-10",
                ["Input.RecurringFeeTypeId"] = feeTypeId.ToString(),
                ["Input.RecurringFeeAmountText"] = "demasiado",
                ["Input.SendInvitation"] = "false",
            });

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("importe válido", html, StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(1, await db.Members.CountAsync());
        }
    }

    private static async Task<int> SeedMonthlyTypeAsync(IServiceProvider services, decimal amount)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(
            name: "Cuota mensual", kind: FeeKind.Periodic, period: FeePeriod.Monthly, defaultAmount: amount);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }
}
