using System.Net;
using System.Net.Http.Headers;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Settings.Support;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Settings;

public sealed class AssociationLogoTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53, 0xDE,
        0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    private static readonly byte[] FakeExe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00];

    private static async Task<int> AddAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = TestData.Member();
        db.Members.Add(member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(TestData.Role(member.Id, AppRole.Admin));
        await db.SaveChangesAsync();
        return member.Id;
    }

    private static MultipartFormDataContent Multipart(
        SettingsHttp.PageTokens tokens, byte[] file, string fileName, string mime)
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent("Asocia"), "Input.Name" },
            { new StringContent("es"), "Input.DefaultCulture" },
            { new StringContent("Europe/Madrid"), "Input.TimeZoneId" },
            { new StringContent(tokens.Token), "__RequestVerificationToken" },
        };
        var image = new ByteArrayContent(file);
        image.Headers.ContentType = new MediaTypeHeaderValue(mime);
        content.Add(image, "Logo", fileName);
        return content;
    }

    private static HttpRequestMessage Get(string url, int memberId)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(TestAuth.MemberHeader, memberId.ToString());
        return request;
    }

    [Fact]
    public async Task UploadPng_AppearsInHeader_AndIsServedWithCache()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddAdminAsync(factory.Services);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);

        var post = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Association", adminId, tokens, Multipart(tokens, Png, "logo.png", "image/png")));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        var logo = await client.SendAsync(Get("/settings/logo", adminId));
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/png", logo.Content.Headers.ContentType?.MediaType);
        Assert.Contains("max-age", logo.Headers.CacheControl?.ToString() ?? "", StringComparison.Ordinal);
        Assert.True(logo.Headers.TryGetValues("X-Content-Type-Options", out var nosniff));
        Assert.Contains("nosniff", string.Join(" ", nosniff), StringComparison.Ordinal);
        Assert.Equal(Png, await logo.Content.ReadAsByteArrayAsync());

        var home = await SettingsHttp.ReadHtmlAsync(await client.SendAsync(Get("/Index", adminId)));
        Assert.Contains("<img class=\"association-logo\" src=\"/settings/logo\"", home, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UploadSvg_IsServedSandboxed()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddAdminAsync(factory.Services);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);
        var svg = System.Text.Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");

        var post = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Association", adminId, tokens, Multipart(tokens, svg, "logo.svg", "image/svg+xml")));

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        var logo = await client.SendAsync(Get("/settings/logo", adminId));
        Assert.Equal(HttpStatusCode.OK, logo.StatusCode);
        Assert.Equal("image/svg+xml", logo.Content.Headers.ContentType?.MediaType);
        Assert.True(logo.Headers.TryGetValues("X-Content-Type-Options", out var svgNosniff));
        Assert.Contains("nosniff", string.Join(" ", svgNosniff), StringComparison.Ordinal);
        Assert.True(logo.Headers.TryGetValues("Content-Security-Policy", out var csp));
        Assert.Equal("default-src 'none'; style-src 'unsafe-inline'; sandbox", string.Join(" ", csp));
    }

    [Fact]
    public async Task UploadExeRenamedToPng_IsRejected()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddAdminAsync(factory.Services);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);

        var response = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Association", adminId, tokens, Multipart(tokens, FakeExe, "logo.png", "image/png")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("no es un PNG", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null((await db.AssociationSettings.FindAsync(1))?.LogoFileName);

        var logo = await client.SendAsync(Get("/settings/logo", adminId));
        Assert.Equal(HttpStatusCode.NotFound, logo.StatusCode);
    }

    [Fact]
    public async Task UploadBiggerThan1Mb_IsRejected()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var adminId = await AddAdminAsync(factory.Services);
        var tokens = await SettingsHttp.GetTokensAsync(client, "/Settings/Association", adminId);
        var big = new byte[1024 * 1024 + 1];
        Array.Fill<byte>(big, 0xFF);
        Array.Copy(Png, big, Png.Length);

        var response = await client.SendAsync(SettingsHttp.Post(
            "/Settings/Association", adminId, tokens, Multipart(tokens, big, "logo.png", "image/png")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await SettingsHttp.ReadHtmlAsync(response);
        Assert.Contains("supera 1 MB", html, StringComparison.Ordinal);
    }
}



