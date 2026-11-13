using System.Net;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Types;

// Vencimiento y adelanto de los tipos mensuales, y asignación a socios.
public sealed class MonthlyFeeTypeTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task CreatePost_MonthlyWithDueDay_SavesBoth()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostFormAsync(
            client, "/Fees/Types/Create", treasurerId,
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Cuota mensual",
                ["Input.Kind"] = FeeKind.Periodic.ToString(),
                ["Input.Period"] = FeePeriod.Monthly.ToString(),
                ["Input.AmountText"] = "150,00",
                ["Input.DueDay"] = "5",
                ["Input.EarlyPaymentDays"] = "3",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var stored = await SingleFeeTypeAsync(factory.Services);
        Assert.Equal(5, stored.DueDay);
        Assert.Equal(3, stored.EarlyPaymentDays);
    }

    [Theory]
    [InlineData("0", "5")]
    [InlineData("29", "5")]
    [InlineData("10", "-1")]
    [InlineData("10", "16")]
    public async Task CreatePost_MonthlyOutOfRange_ShowsError_AndDoesNotSave(string dueDay, string early)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostFormAsync(
            client, "/Fees/Types/Create", treasurerId,
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Cuota mensual",
                ["Input.Kind"] = FeeKind.Periodic.ToString(),
                ["Input.Period"] = FeePeriod.Monthly.ToString(),
                ["Input.AmountText"] = "150,00",
                ["Input.DueDay"] = dueDay,
                ["Input.EarlyPaymentDays"] = early,
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        if (dueDay is "0" or "29")
        {
            Assert.Contains("entre 1 y 28", html, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("entre 0 y 15", html, StringComparison.Ordinal);
        }

        Assert.Equal(0, await CountFeeTypesAsync(factory.Services));
    }

    [Fact]
    public async Task CreatePost_Annual_ResetsMonthlyFields()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostFormAsync(
            client, "/Fees/Types/Create", treasurerId,
            new Dictionary<string, string?>
            {
                ["Input.Name"] = "Cuota anual",
                ["Input.Kind"] = FeeKind.Periodic.ToString(),
                ["Input.Period"] = FeePeriod.Annual.ToString(),
                ["Input.AmountText"] = "60,00",
                ["Input.DueDay"] = "5",
                ["Input.EarlyPaymentDays"] = "3",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var stored = await SingleFeeTypeAsync(factory.Services);
        Assert.Equal(10, stored.DueDay);
        Assert.Equal(5, stored.EarlyPaymentDays);
    }

    private static async Task<int> AddMemberAsync(IServiceProvider services, AppRole? role = null)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();

        if (role.HasValue)
        {
            db.MemberRoles.Add(TestData.Role(member.Id, role.Value));
            await db.SaveChangesAsync();
        }

        return member.Id;
    }

    private static async Task<FeeType> SingleFeeTypeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.SingleAsync();
    }

    private static async Task<int> CountFeeTypesAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.CountAsync();
    }

    private static Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string url, int memberId, Dictionary<string, string?> form) =>
        Members.MembersTestHelper.PostFormAsync(client, memberId, url, form);
}
