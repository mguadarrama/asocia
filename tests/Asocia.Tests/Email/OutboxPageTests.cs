using System.Globalization;
using System.Net;
using System.Security.Claims;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Asocia.Web.Resources.Email;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Asocia.Tests.Email;

public sealed class OutboxPageTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private static HttpRequestMessage PageRequest(int memberId) =>
        new(HttpMethod.Get, "/Email/Outbox") { Headers = { { TestAuth.MemberHeader, memberId.ToString() } } };

    // Criterio 7: un socio sin rol Admin recibe 403 en /Email/Outbox.
    [Fact]
    public async Task Outbox_WithoutAdminRole_ReturnsForbidden()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        var client = factory.CreateClient();
        var memberId = await EmailTestSetup.AddMemberAsync(factory.Services);

        var response = await client.SendAsync(PageRequest(memberId));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Outbox_WithAdminRole_ReturnsOk()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        var client = factory.CreateClient();
        var memberId = await EmailTestSetup.AddMemberAsync(factory.Services, AppRole.Admin);

        var response = await client.SendAsync(PageRequest(memberId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Criterio 9: textos de la pagina en los dos idiomas.
    [Fact]
    public async Task Outbox_RendersInSpanish_AndCatalan()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        var client = factory.CreateClient();
        var memberId = await EmailTestSetup.AddMemberAsync(factory.Services, AppRole.Admin);

        var spanish = await (await client.SendAsync(PageRequest(memberId))).Content.ReadAsStringAsync();
        Assert.Contains("Cola de emails", spanish, StringComparison.Ordinal);

        var catalanRequest = PageRequest(memberId);
        catalanRequest.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        var catalan = await (await client.SendAsync(catalanRequest)).Content.ReadAsStringAsync();
        Assert.Contains("Cua de correus", catalan, StringComparison.Ordinal);
    }

    // Criterio 9: el localizador del modulo resuelve en los dos idiomas.
    [Fact]
    public void EmailText_ResolvesInSpanish_AndCatalan()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var localizer = scope.ServiceProvider.GetRequiredService<IStringLocalizer<EmailText>>();

        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("es");
        try
        {
            Assert.Equal("Cola de emails", localizer["Outbox_Title"].Value);
            Assert.Contains("{0}", localizer["Email_FooterReason"].Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        }

        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("ca");
        try
        {
            Assert.Equal("Cua de correus", localizer["Outbox_Title"].Value);
            Assert.Contains("{0}", localizer["Email_FooterReason"].Value, StringComparison.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        }
    }

    [Fact]
    public async Task Outbox_RetryPost_ReturnsFailedToPending()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        factory.CreateClient();
        var memberId = await EmailTestSetup.AddMemberAsync(factory.Services, AppRole.Admin);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.OutboxMessages.Add(
                new OutboxMessage
                {
                    ToAddress = "fallido@example.org",
                    Subject = "Aviso que fallo",
                    HtmlBody = "<p>Hola</p>",
                    TextBody = "Hola",
                    Priority = EmailPriority.Normal,
                    Status = OutboxStatus.Failed,
                    Attempts = 5,
                    NotBeforeUtc = DateTime.UtcNow,
                    CreatedAtUtc = DateTime.UtcNow,
                    LastError = "InvalidOperationException: fallo simulado",
                    Category = "notice",
                });
            await db.SaveChangesAsync();
        }

        // La pagina lista el fallido sin mostrar el cuerpo.
        var client = factory.CreateClient();
        var html = await (await client.SendAsync(PageRequest(memberId))).Content.ReadAsStringAsync();
        Assert.Contains("Aviso que fallo", html, StringComparison.Ordinal);
        Assert.Contains("fallido@example.org", html, StringComparison.Ordinal);

        // El POST con antiforgery se cubre en el test E2E; aqui se ejerce
        // el handler con el mismo PageContext que usaria la peticion.
        IActionResult result;
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var model = new Asocia.Web.Pages.Email.OutboxModel(
                services.GetRequiredService<AsociaDbContext>(),
                services.GetRequiredService<OutboxProcessor>(),
                services.GetRequiredService<Asocia.Infrastructure.Email.OutboxSignal>(),
                services.GetRequiredService<TimeProvider>(),
                services.GetRequiredService<Asocia.Web.Localization.LocalTime>(),
                services.GetRequiredService<IStringLocalizer<Asocia.Web.Resources.Email.EmailText>>());
            var httpContext = new DefaultHttpContext
            {
                RequestServices = services,
                User = new ClaimsPrincipal(
                    new ClaimsIdentity(
                        [new Claim(ClaimTypes.Role, nameof(AppRole.Admin))],
                        TestAuth.Scheme)),
            };
            model.PageContext = new PageContext(
                new ActionContext(httpContext, new RouteData(), new ActionDescriptor()));
            result = await model.OnPostRetryAsync(default);
        }

        Assert.IsType<RedirectToPageResult>(result);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Equal(OutboxStatus.Pending, row.Status);
            Assert.Equal(0, row.Attempts);
            Assert.Null(row.LastError);
        }
    }

    // Entrada de menu «Emails» con politica Admin.
    [Fact]
    public async Task EmailsMenu_Visible_ToAdmin_Hidden_FromMember()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        var client = factory.CreateClient();
        var adminId = await EmailTestSetup.AddMemberAsync(factory.Services, AppRole.Admin);
        var memberId = await EmailTestSetup.AddMemberAsync(factory.Services);

        var adminHome = await (await client.SendAsync(HomeRequest(adminId))).Content.ReadAsStringAsync();
        Assert.Contains("/Email/Outbox", adminHome, StringComparison.Ordinal);

        var memberHome = await (await client.SendAsync(HomeRequest(memberId))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("/Email/Outbox", memberHome, StringComparison.Ordinal);
    }

    private static HttpRequestMessage HomeRequest(int memberId) =>
        new(HttpMethod.Get, "/") { Headers = { { TestAuth.MemberHeader, memberId.ToString() } } };
}
