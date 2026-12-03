using System.Net;
using Asocia.Core.Auth;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Asocia.Tests.Auth;

public sealed class MagicLinkTests
{
    // Sonda solo para tests: devuelve el esquema que ve la app.
    private sealed class SchemeProbeFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.UseEndpoints(endpoints =>
                endpoints.MapGet(
                    "/__test/scheme",
                    (HttpContext context) => Results.Text(
                        context.Request.IsHttps.ToString(),
                        "text/plain")));
        };
    }

    private static Dictionary<string, string?> BehindProxySettings()
    {
        var settings = AuthFixture.Settings();
        settings["Asocia:BehindProxy"] = "true";
        return settings;
    }

    // Las factorias de test arrancan en Development: la cookie se emite
    // segun el esquema de la peticion y el login por HTTP funciona.
    [Fact]
    public void DefaultTestEnvironment_IsDevelopment()
    {
        using var fixture = new AuthFixture();

        var env = fixture.Services.GetRequiredService<IHostEnvironment>();

        Assert.Equal(Environments.Development, env.EnvironmentName);
    }

    // Revisión [ALTA]: con entorno Production la cookie lleva Secure.
    [Fact]
    public async Task ProductionCookie_IsSecure()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings(), environment: "Production");
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "segura@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var login = await ConsumeAsync(fixture, raw);

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var setCookie = login.Headers.GetValues("Set-Cookie")
            .FirstOrDefault(v => v.Contains("Asocia.Auth=", StringComparison.Ordinal));
        Assert.NotNull(setCookie);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    // Revisión [ALTA]: con BehindProxy, dos IP (X-Forwarded-For) tienen
    // cuotas separadas. Sin token antiforgery: aceptada = 400, limitada =
    // 302 al login de React (/app/login), que es la entrada por defecto.
    [Fact]
    public async Task RateLimit_IsPerForwardedIp()
    {
        using var fixture = new AuthFixture(BehindProxySettings());

        static HttpRequestMessage LoginAs(string ip)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/Auth/Login")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>()),
            };
            request.Headers.Add("X-Forwarded-For", ip);
            return request;
        }

        for (var i = 0; i < 10; i++)
        {
            var accepted = await fixture.Client.SendAsync(LoginAs("10.0.0.1"));
            Assert.Equal(HttpStatusCode.BadRequest, accepted.StatusCode);
        }

        var limited = await fixture.Client.SendAsync(LoginAs("10.0.0.1"));
        Assert.Equal(HttpStatusCode.Redirect, limited.StatusCode);
        Assert.Equal("/app/login", limited.Headers.Location?.ToString());

        var other = await fixture.Client.SendAsync(LoginAs("10.0.0.2"));
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
    }

    // Revisión [ALTA]: con X-Forwarded-Proto: https la app ve HTTPS.
    [Fact]
    public async Task ForwardedProto_UpdatesScheme()
    {
        using var fixture = new AuthFixture(
            BehindProxySettings(),
            configure: services => services.AddSingleton<IStartupFilter, SchemeProbeFilter>());

        var forwarded = new HttpRequestMessage(HttpMethod.Get, "/__test/scheme");
        forwarded.Headers.Add("X-Forwarded-Proto", "https");
        var https = await fixture.Client.SendAsync(forwarded);
        Assert.Equal("True", await https.Content.ReadAsStringAsync());

        var direct = await fixture.Client.GetAsync("/__test/scheme");
        Assert.Equal("False", await direct.Content.ReadAsStringAsync());
    }

    // Revisión [MEDIA]: dos consumos con lectura previa al primero solo
    // dejan entrar al primero. El segundo ambito lee el token (valido) con
    // su propio DbContext antes de que el primero consuma, asi que su
    // prechequeo pasa con datos obsoletos y solo el UPDATE atomico lo para.
    [Fact]
    public async Task ConcurrentConsume_OnlyFirstSucceeds()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "carrera@example.org");
        var raw = await RequestLinkAsync(fixture, member.Email!);

        MagicLinkValidationResult first;
        MagicLinkValidationResult second;
        using (var scope1 = fixture.Services.CreateScope())
        using (var scope2 = fixture.Services.CreateScope())
        {
            var service1 = scope1.ServiceProvider.GetRequiredService<IMagicLinkService>();
            var service2 = scope2.ServiceProvider.GetRequiredService<IMagicLinkService>();

            var stale = await service2.ValidateAsync(raw);
            Assert.True(stale.IsValid);

            first = await service1.ConsumeAsync(raw);
            second = await service2.ConsumeAsync(raw);
        }

        Assert.True(first.IsValid);
        Assert.False(second.IsValid);
        Assert.Equal(MagicLinkFailure.Used, second.Failure);
    }

    // Criterio 2: un email desconocido muestra el mismo mensaje y no encola nada.
    [Fact]
    public async Task UnknownEmail_ShowsSameMessage_AndEnqueuesNothing()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());

        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");
        var post = await AuthFixture.PostFormAsync(
            fixture.Client,
            "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = "desconegut@example.org" },
            token);

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        var location = post.Headers.Location?.ToString() ?? "";
        Assert.StartsWith("/Auth/Login", location, StringComparison.Ordinal);
        Assert.Contains("sent=1", location, StringComparison.Ordinal);

        var page = await fixture.Client.GetAsync(post.Headers.Location);
        var html = WebUtility.HtmlDecode(await page.Content.ReadAsStringAsync());
        Assert.Contains("Si este email está en el registro", html, StringComparison.Ordinal);

        await AuthFixture.WaitForQueueDrainedAsync(fixture.Services);
        Assert.Equal(0, await CountOutboxAsync(fixture.Services));
    }

    // Criterio 3a: un enlace usado dos veces falla la segunda vez.
    [Fact]
    public async Task ReusedLink_FailsSecondTime()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia1@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var first = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/", first.Headers.Location?.ToString());

        var home = await fixture.Client.GetAsync("/Index");
        Assert.Contains(member.FullName, await home.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var second = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var html = await second.Content.ReadAsStringAsync();
        Assert.Contains("Este enlace ya no vale", html, StringComparison.Ordinal);
        Assert.Contains("/Auth/Login", html, StringComparison.Ordinal);
    }

    // Criterio 3b: un enlace abierto despues de 16 minutos falla.
    [Fact]
    public async Task ExpiredLink_Fails()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia2@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        fixture.Time.Advance(TimeSpan.FromMinutes(16));

        var response = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "Este enlace ya no vale",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }

    // Criterio 4: el GET con token redirige sin mostrar nada y no consume.
    // La pagina limpia muestra el boton; el POST posterior si funciona.
    [Fact]
    public async Task GetVerify_DoesNotConsume()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia3@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var get = await fixture.Client.GetAsync("/Auth/Verify?token=" + Uri.EscapeDataString(raw));
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.DoesNotContain("token=", get.Headers.Location?.ToString() ?? "", StringComparison.Ordinal);

        var page = await fixture.Client.GetAsync(get.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Entrar", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Null(await UsedAtAsync(fixture.Services, member.Id));

        var post = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.NotNull(await UsedAtAsync(fixture.Services, member.Id));
    }

    // Criterio 5: en la base de datos solo esta el hash, nunca el token en claro.
    [Fact]
    public async Task Database_StoresOnlyHash()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia4@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.MagicLinkTokens.SingleAsync(t => t.MemberId == member.Id);
        Assert.Equal(MagicLinkTokens.Hash(raw), row.TokenHash);
        Assert.Equal(64, row.TokenHash.Length);
        Assert.NotEqual(raw, row.TokenHash);
    }

    // Criterio 6: un socio con sesion abierta al que dan de baja pierde la sesion.
    [Fact]
    public async Task DeactivatedMember_LosesSession()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(
            fixture.Services, "admin1@example.org", role: AppRole.Admin);

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var login = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var before = await fixture.Client.GetAsync("/Email/Outbox");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        await DeactivateAsync(fixture.Services, member.Id);
        fixture.Time.Advance(TimeSpan.FromMinutes(6));

        var after = await fixture.Client.GetAsync("/Email/Outbox");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.Contains("/app/login", after.Headers.Location?.ToString() ?? "", StringComparison.Ordinal);
    }

    // Criterio 7: la cuarta peticion de enlace para el mismo email en 15 minutos no encola nada.
    [Fact]
    public async Task FourthRequest_EnqueuesNothing()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia5@example.org");

        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");
        for (var i = 0; i < 4; i++)
        {
            var post = await AuthFixture.PostFormAsync(
                fixture.Client,
                "/Auth/Login",
                new Dictionary<string, string> { ["Email"] = member.Email! },
                token);
            Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        }

        // La emision es asincrona: el consumidor deja como mucho 3.
        await AuthFixture.WaitForOutboxAsync(fixture.Services, member.Email!, 3);
        await AuthFixture.WaitForQueueDrainedAsync(fixture.Services);
        Assert.Equal(3, await CountOutboxAsync(fixture.Services));
    }

    // Criterio 8: con BootstrapAdminEmail y la base de datos vacia, se crea un
    // administrador que puede entrar.
    [Fact]
    public async Task BootstrapAdmin_Created_AndCanSignIn()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings(bootstrapAdmin: "admin@example.org"));

        var admin = await WaitForAdminAsync(fixture.Services);
        Assert.Equal("admin@example.org", admin.Email);

        var raw = await RequestLinkAsync(fixture, admin.Email!);
        var login = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var home = await fixture.Client.GetAsync("/Index");
        Assert.Contains(admin.FullName, await home.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // Criterio 9: un returnUrl externo se ignora.
    [Fact]
    public async Task ExternalReturnUrl_IsIgnored()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia6@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var response = await ConsumeAsync(fixture, raw, "https://evil.example");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.ToString() ?? "";
        Assert.DoesNotContain("evil.example", location, StringComparison.Ordinal);
        Assert.Equal("/", location);
    }

    // Criterio 10: el email del enlace sale en catalan si el socio tiene
    // PreferredCulture = ca.
    [Fact]
    public async Task CatalanMember_ReceivesCatalanEmail()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(
            fixture.Services, "socia7@example.org", culture: "ca");

        await RequestLinkAsync(fixture, member.Email!);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.OutboxMessages.SingleAsync(m => m.ToAddress == member.Email);
        Assert.Equal(EmailPriority.High, row.Priority);
        Assert.Equal("magic-link", row.Category);
        Assert.Contains("enllaç", row.Subject, StringComparison.Ordinal);

        // El cuerpo viaja cifrado: ni el token ni el texto en claro estan
        // en la base de datos.
        Assert.DoesNotContain("minuts", row.HtmlBody, StringComparison.Ordinal);
        var html = AuthFixture.DecryptBody(fixture.Services, row.HtmlBody);
        Assert.Contains("minuts", html, StringComparison.Ordinal);
        Assert.DoesNotContain("minutos", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logout_Post_SignsOut()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia8@example.org");

        var formToken = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");
        var raw = await RequestLinkAsync(fixture, member.Email!, formToken);
        var login = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        // La portada ya es React: para ver la cabecera de Razor se usa una
        // pagina suya que sigue existiendo hasta su retirada.
        var home = await fixture.Client.GetAsync("/Privacy");
        Assert.Contains("Salir", await home.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // El token antiforgery esta ligado al usuario: tras entrar hay que
        // sacar uno nuevo de una pagina ya autenticada (el formulario de
        // salir de la cabecera).
        var homeHtml = await (await fixture.Client.GetAsync("/Privacy")).Content.ReadAsStringAsync();
        var logout = await AuthFixture.PostFormAsync(
            fixture.Client,
            "/Auth/Logout",
            new Dictionary<string, string>(),
            AuthFixture.ExtractFirstAntiforgeryToken(homeHtml));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);

        // Sin sesion, la pagina publica de privacidad ya no enseña la cabecera
        // de socio: vuelve a ofrecer «Entrar».
        var after = await fixture.Client.GetAsync("/Privacy");
        var html = await after.Content.ReadAsStringAsync();
        Assert.DoesNotContain(member.FullName, html, StringComparison.Ordinal);
        Assert.Contains("Entrar", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PurgeExpired_RemovesOnlyOldTokens()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia9@example.org");

        await RequestLinkAsync(fixture, member.Email!);
        fixture.Time.Advance(TimeSpan.FromDays(8));
        await RequestLinkAsync(fixture, member.Email!);

        int removed;
        using (var scope = fixture.Services.CreateScope())
        {
            var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
            removed = await magic.PurgeExpiredAsync();
        }

        Assert.Equal(1, removed);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(1, await db.MagicLinkTokens.CountAsync());
        }
    }

    // Punto 1: el token en claro no esta en ninguna columna de texto de la
    // base de datos, y el transporte recibe el enlace correcto al enviar.
    [Fact]
    public async Task IssuedLink_IsEncryptedInDatabase_AndArrivesDecrypted()
    {
        var settings = AuthFixture.Settings();
        settings["Email:Smtp:Host"] = "smtp.example.org";
        settings["Email:FromAddress"] = "no-reply@example.org";
        using var fixture = new AuthFixture(settings);
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "xifrat@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        await AssertNoTextColumnContainsAsync(fixture.Services, raw);

        int sent;
        using (var scope = fixture.Services.CreateScope())
        {
            sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        Assert.Equal(1, sent);
        EmailMessage delivered;
        using (var scope = fixture.Services.CreateScope())
        {
            var transport = (Asocia.Tests.Support.FakeEmailTransport)scope.ServiceProvider
                .GetRequiredService<IEmailTransport>();
            delivered = Assert.Single(transport.Sent);
        }

        Assert.Contains(raw, delivered.TextBody, StringComparison.Ordinal);
        Assert.Contains(raw, delivered.HtmlBody, StringComparison.Ordinal);
        await AssertNoTextColumnContainsAsync(fixture.Services, raw);
    }

    // Puntos 2 y 3: desconocido, activo y con formato invalido devuelven
    // la misma respuesta inmediata; solo el activo recibe email despues.
    [Fact]
    public async Task LoginPost_ReturnsSameResponse_ForUnknownActiveAndMalformed()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "mateixa@example.org");
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");

        var emails = new[] { "desconegut@example.org", member.Email!, "no-es-un-email" };
        var responses = new List<HttpResponseMessage>();
        foreach (var email in emails)
        {
            responses.Add(
                await AuthFixture.PostFormAsync(
                    fixture.Client,
                    "/Auth/Login",
                    new Dictionary<string, string> { ["Email"] = email },
                    token));
        }

        Assert.All(
            responses,
            response =>
            {
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal("/Auth/Login?sent=1", response.Headers.Location?.ToString());
            });

        await AuthFixture.WaitForOutboxAsync(fixture.Services, member.Email!, 1);
        await AuthFixture.WaitForQueueDrainedAsync(fixture.Services);
        Assert.Equal(1, await CountOutboxAsync(fixture.Services));
    }

    // Puntos 2 y 3: 10 peticiones concurrentes del mismo email crean como
    // mucho MaxLinksPerEmail tokens, porque el consumidor serializa.
    [Fact]
    public async Task ConcurrentRequests_ForSameEmail_CreateThreeTokensAtMost()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "concurrent@example.org");
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");

        var posts = Enumerable.Range(0, 10).Select(_ => AuthFixture.PostFormAsync(
            fixture.Client,
            "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = member.Email! },
            token));
        var responses = await Task.WhenAll(posts);
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Redirect, response.StatusCode));

        await AuthFixture.WaitForOutboxAsync(fixture.Services, member.Email!, 3);
        await AuthFixture.WaitForQueueDrainedAsync(fixture.Services);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(3, await db.MagicLinkTokens.CountAsync(t => t.MemberId == member.Id));
        Assert.Equal(3, await db.OutboxMessages.CountAsync(m => m.ToAddress == member.Email));
    }

    // Punto 4: con un enlace pendiente y sesion abierta, cambiar el email
    // revoca el enlace y la sesion cae en la siguiente validacion.
    [Fact]
    public async Task EmailChange_RevokesPendingLink_AndDropsSession()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "abans@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var login = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        string oldStamp;
        using (var scope = fixture.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var current = await db.Members.SingleAsync(m => m.Id == member.Id);
            oldStamp = current.SecurityStamp;
            await registry.UpdateAsync(
                member.Id,
                new Member
                {
                    MemberNumber = current.MemberNumber,
                    FirstName = current.FirstName,
                    LastName = current.LastName,
                    Email = "despres@example.org",
                    Phone = current.Phone,
                    NationalId = current.NationalId,
                    JoinedOn = current.JoinedOn,
                });
            Assert.NotEqual(oldStamp, current.SecurityStamp);
        }

        var reuse = await ConsumeAsync(fixture, raw);
        Assert.Equal(HttpStatusCode.OK, reuse.StatusCode);
        Assert.Contains(
            "Este enlace ya no vale",
            await reuse.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);

        fixture.Time.Advance(TimeSpan.FromMinutes(6));
        var home = await fixture.Client.GetAsync("/Index");
        var html = await home.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Abans", html, StringComparison.Ordinal);
        Assert.Contains("Entrar", html, StringComparison.Ordinal);
    }

    // Punto 5: el GET con token redirige a una URL sin token.
    [Fact]
    public async Task VerifyGet_WithToken_RedirectsToCleanUrl()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());

        var get = await fixture.Client.GetAsync("/Auth/Verify?token=cualquier-token");

        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        var location = get.Headers.Location?.ToString() ?? "";
        Assert.StartsWith("/Auth/Verify", location, StringComparison.Ordinal);
        Assert.DoesNotContain("token=", location, StringComparison.Ordinal);
        Assert.DoesNotContain("cualquier-token", location, StringComparison.Ordinal);
    }

    // Punto 5: Verify sirve Referrer-Policy: no-referrer y
    // Cache-Control: no-store.
    [Fact]
    public async Task Verify_SetsSecurityHeaders()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "capcalera@example.org");

        var raw = await RequestLinkAsync(fixture, member.Email!);
        var redirect = await fixture.Client.GetAsync("/Auth/Verify?token=" + Uri.EscapeDataString(raw));
        Assert.Equal(
            "no-referrer",
            redirect.Headers.GetValues("Referrer-Policy").Single());
        Assert.True(redirect.Headers.CacheControl?.NoStore);

        var page = await fixture.Client.GetAsync(redirect.Headers.Location);
        Assert.Equal(
            "no-referrer",
            page.Headers.GetValues("Referrer-Policy").Single());
        Assert.True(page.Headers.CacheControl?.NoStore);
    }

    private static async Task AssertNoTextColumnContainsAsync(IServiceProvider services, string value)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        await db.Database.OpenConnectionAsync();
        try
        {
            var connection = db.Database.GetDbConnection();
            var tables = new List<string>();
            using (var list = connection.CreateCommand())
            {
                list.CommandText =
                    "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
                using var reader = await list.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    tables.Add(reader.GetString(0));
                }
            }

            foreach (var table in tables)
            {
                var columns = new List<string>();
                using (var pragma = connection.CreateCommand())
                {
                    pragma.CommandText = $"PRAGMA table_info(\"{table}\")";
                    using var reader = await pragma.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        var type = reader.IsDBNull(3) ? "" : reader.GetString(3);
                        if (type.Length == 0
                            || type.Contains("TEXT", StringComparison.OrdinalIgnoreCase)
                            || type.Contains("CHAR", StringComparison.OrdinalIgnoreCase)
                            || type.Contains("CLOB", StringComparison.OrdinalIgnoreCase))
                        {
                            columns.Add(reader.GetString(1));
                        }
                    }
                }

                foreach (var column in columns)
                {
                    using var count = connection.CreateCommand();
                    count.CommandText =
                        $"SELECT COUNT(*) FROM \"{table}\" WHERE \"{column}\" LIKE '%' || @value || '%'";
                    var parameter = count.CreateParameter();
                    parameter.ParameterName = "@value";
                    parameter.Value = value;
                    count.Parameters.Add(parameter);
                    Assert.Equal(0, Convert.ToInt32(await count.ExecuteScalarAsync()));
                }
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<string> RequestLinkAsync(AuthFixture fixture, string email, string? formToken = null)
    {
        // Cuenta antes del POST: la espera posterior pide count+1, asi una
        // segunda llamada con la misma direccion no vuelve sin esperar.
        var before = await CountOutboxForAsync(fixture.Services, email);
        formToken ??= await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");
        var post = await AuthFixture.PostFormAsync(
            fixture.Client,
            "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = email },
            formToken);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        // La emision es asincrona: el consumidor procesa la cola en
        // segundo plano.
        await AuthFixture.WaitForOutboxAsync(fixture.Services, email, before + 1);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.OutboxMessages
            .Where(m => m.ToAddress == email)
            .OrderByDescending(m => m.Id)
            .FirstAsync();
        var html = AuthFixture.DecryptBody(fixture.Services, row.HtmlBody);
        return AuthFixture.ExtractTokenFromOutbox(html);
    }

    private static async Task<int> CountOutboxForAsync(IServiceProvider services, string email)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.OutboxMessages.CountAsync(m => m.ToAddress == email);
    }

    private static async Task<HttpResponseMessage> ConsumeAsync(
        AuthFixture fixture, string raw, string? returnUrl = null)
    {
        var url = "/Auth/Verify?token=" + Uri.EscapeDataString(raw)
            + (returnUrl is null ? "" : "&returnUrl=" + Uri.EscapeDataString(returnUrl));

        // El GET con token no muestra nada: lo guarda en TempData y
        // redirige a una URL sin token.
        var get = await fixture.Client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        var location = get.Headers.Location?.ToString() ?? "";
        Assert.DoesNotContain("token=", location, StringComparison.Ordinal);

        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, location);
        var form = new Dictionary<string, string>();
        if (returnUrl is not null)
        {
            form["ReturnUrl"] = returnUrl;
        }

        return await AuthFixture.PostFormAsync(fixture.Client, location, form, token);
    }

    private static async Task<int> CountOutboxAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.OutboxMessages.CountAsync();
    }

    private static async Task<DateTime?> UsedAtAsync(IServiceProvider services, int memberId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.MagicLinkTokens.SingleAsync(t => t.MemberId == memberId);
        return row.UsedAtUtc;
    }

    private static async Task DeactivateAsync(IServiceProvider services, int memberId)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = await db.Members.SingleAsync(m => m.Id == memberId);
        member.LeftOn = DateOnly.FromDateTime(
            scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        member.LeaveReason = LeaveReason.Voluntary;
        await db.SaveChangesAsync();
    }

    private static async Task<Member> WaitForAdminAsync(IServiceProvider services)
    {
        for (var i = 0; i < 50; i++)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var adminId = await db.MemberRoles
                .Where(r => r.Role == AppRole.Admin)
                .Select(r => r.MemberId)
                .FirstOrDefaultAsync();
            if (adminId != 0)
            {
                return (await db.Members.FindAsync(adminId))!;
            }

            await Task.Delay(200);
        }

        throw new Xunit.Sdk.XunitException("El administrador inicial no se ha creado.");
    }
}
