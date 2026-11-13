using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees.Types;

public sealed class FeeTypePagesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Create_PeriodicWithoutPeriod_ShowsValidationError_AndDoesNotSave()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostFormAsync(
            client,
            "/Fees/Types/Create",
            treasurerId,
            new Dictionary<string, string>
            {
                ["Input.Name"] = "Cuota anual",
                ["Input.Kind"] = FeeKind.Periodic.ToString(),
                ["Input.Period"] = FeePeriod.None.ToString(),
                ["Input.AmountText"] = "60,00",
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("necesita una periodicidad", html, StringComparison.Ordinal);
        Assert.Equal(0, await CountFeeTypesAsync(factory.Services));
    }

    [Theory]
    [InlineData("12.50")]
    [InlineData("12,50")]
    public async Task Create_AcceptsDotAndComma_AsTwelveFifty(string amountText)
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var response = await PostFormAsync(
            client,
            "/Fees/Types/Create",
            treasurerId,
            new Dictionary<string, string>
            {
                ["Input.Name"] = $"Cuota {amountText}",
                ["Input.Kind"] = FeeKind.Periodic.ToString(),
                ["Input.Period"] = FeePeriod.Annual.ToString(),
                ["Input.AmountText"] = amountText,
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var stored = await SingleFeeTypeAsync(factory.Services);
        Assert.Equal(12.50m, stored.DefaultAmount);
    }

    [Fact]
    public async Task Delete_TypeWithCharges_IsBlocked_AndDeactivateWorks()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        var feeTypeId = await AddFeeTypeWithChargeAsync(factory.Services);

        var delete = await PostFormAsync(
            client,
            "/Fees/Types?handler=Delete",
            treasurerId,
            new Dictionary<string, string> { ["id"] = feeTypeId.ToString() });

        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        var html = await delete.Content.ReadAsStringAsync();
        Assert.Contains("no se puede borrar", html, StringComparison.Ordinal);
        Assert.NotNull(await FindFeeTypeAsync(factory.Services, feeTypeId));

        var toggle = await PostFormAsync(
            client,
            "/Fees/Types?handler=ToggleActive",
            treasurerId,
            new Dictionary<string, string> { ["id"] = feeTypeId.ToString() });

        Assert.Equal(HttpStatusCode.Redirect, toggle.StatusCode);
        var deactivated = await FindFeeTypeAsync(factory.Services, feeTypeId);
        Assert.NotNull(deactivated);
        Assert.False(deactivated.IsActive);
    }

    [Fact]
    public async Task Delete_TypeWithoutCharges_RemovesIt()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        var feeTypeId = await AddFeeTypeAsync(factory.Services);

        var delete = await PostFormAsync(
            client,
            "/Fees/Types?handler=Delete",
            treasurerId,
            new Dictionary<string, string> { ["id"] = feeTypeId.ToString() });

        Assert.Equal(HttpStatusCode.Redirect, delete.StatusCode);
        Assert.Null(await FindFeeTypeAsync(factory.Services, feeTypeId));
    }

    [Fact]
    public async Task Index_ShowsOnlyActiveByDefault_AllWithFilter()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);
        await AddFeeTypeAsync(factory.Services, name: "Cuota activa", isActive: true);
        await AddFeeTypeAsync(factory.Services, name: "Cuota antigua", isActive: false);

        var activeOnly = await SendAsync(client, HttpMethod.Get, "/Fees/Types", treasurerId);
        var activeHtml = await activeOnly.Content.ReadAsStringAsync();
        Assert.Contains("Cuota activa", activeHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("Cuota antigua", activeHtml, StringComparison.Ordinal);

        var all = await SendAsync(client, HttpMethod.Get, "/Fees/Types?show=all", treasurerId);
        var allHtml = await all.Content.ReadAsStringAsync();
        Assert.Contains("Cuota activa", allHtml, StringComparison.Ordinal);
        Assert.Contains("Cuota antigua", allHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Index_WithoutRoles_ReturnsForbidden()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var memberId = await AddMemberAsync(factory.Services);

        var response = await SendAsync(client, HttpMethod.Get, "/Fees/Types", memberId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Index_WithCatalanCookie_ShowsCatalanTexts()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var treasurerId = await AddMemberAsync(factory.Services, AppRole.Treasurer);

        var request = new HttpRequestMessage(HttpMethod.Get, "/Fees/Types");
        request.Headers.Add(TestAuth.MemberHeader, treasurerId.ToString());
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Tipus de quota", html, StringComparison.Ordinal);
        Assert.Contains("Nou tipus de quota", html, StringComparison.Ordinal);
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

    private static async Task<int> AddFeeTypeAsync(IServiceProvider services, string name = "Cuota anual", bool isActive = true)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var feeType = TestData.FeeType(name: name, isActive: isActive);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<int> AddFeeTypeWithChargeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        var feeType = TestData.FeeType();
        db.Members.Add(member);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        db.FeeCharges.Add(TestData.FeeCharge(member.Id, feeType.Id));
        await db.SaveChangesAsync();
        return feeType.Id;
    }

    private static async Task<int> CountFeeTypesAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.CountAsync();
    }

    private static async Task<FeeType> SingleFeeTypeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.SingleAsync();
    }

    private static async Task<FeeType?> FindFeeTypeAsync(IServiceProvider services, int id)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.FeeTypes.FindAsync(id);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, int memberId)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        string url,
        int memberId,
        Dictionary<string, string> form)
    {
        var get = await SendAsync(client, HttpMethod.Get, GetUrl(url), memberId);
        get.EnsureSuccessStatusCode();
        var token = ExtractAntiforgeryToken(await get.Content.ReadAsStringAsync());

        form["__RequestVerificationToken"] = token;
        var post = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new FormUrlEncodedContent(form),
        };
        post.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return await client.SendAsync(post);
    }

    private static string GetUrl(string url)
    {
        var query = url.IndexOf('?');
        return query < 0 ? url : url[..query];
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var input = Regex.Match(html, @"<input[^>]*name=""__RequestVerificationToken""[^>]*>");
        Assert.True(input.Success, "La página no trae token antifalsificación.");
        var value = Regex.Match(input.Value, @"value=""([^""]+)""");
        Assert.True(value.Success, "El token antifalsificación no tiene valor.");
        return value.Groups[1].Value;
    }
}
