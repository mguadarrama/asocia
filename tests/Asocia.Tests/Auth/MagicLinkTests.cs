using Asocia.Core.Auth;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Auth;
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

// Enlaces magicos: emision, caducidad, consumo atomico, hash, purga y
// contenido del email. La entrada por HTTP la cubren los tests de la API y
// el recorrido de Playwright de React; aqui se prueba el servicio.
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
    // segun el esquema de la peticion.
    [Fact]
    public void DefaultTestEnvironment_IsDevelopment()
    {
        using var fixture = new AuthFixture();

        var env = fixture.Services.GetRequiredService<IHostEnvironment>();

        Assert.Equal(Environments.Development, env.EnvironmentName);
    }

    // Con X-Forwarded-Proto: https la app ve HTTPS.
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

    // Dos consumos con lectura previa al primero solo dejan entrar al primero.
    [Fact]
    public async Task ConcurrentConsume_OnlyFirstSucceeds()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "carrera@example.org");
        var raw = await IssueAsync(fixture, member.Email!);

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

    // En la base de datos solo esta el hash, nunca el token en claro.
    [Fact]
    public async Task Database_StoresOnlyHash()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia4@example.org");

        var raw = await IssueAsync(fixture, member.Email!);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.MagicLinkTokens.SingleAsync(t => t.MemberId == member.Id);
        Assert.Equal(MagicLinkTokens.Hash(raw), row.TokenHash);
        Assert.Equal(64, row.TokenHash.Length);
        Assert.NotEqual(raw, row.TokenHash);
    }

    // Un enlace abierto despues de 16 minutos ya no vale.
    [Fact]
    public async Task ExpiredLink_Fails()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia2@example.org");
        var raw = await IssueAsync(fixture, member.Email!);

        fixture.Time.Advance(TimeSpan.FromMinutes(16));

        using var scope = fixture.Services.CreateScope();
        var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
        var result = await magic.ConsumeAsync(raw);
        Assert.False(result.IsValid);
        Assert.Equal(MagicLinkFailure.Expired, result.Failure);
    }

    // La cuarta peticion de enlace para el mismo email en 15 minutos no crea
    // ningun token mas.
    [Fact]
    public async Task FourthRequest_DoesNotIssueAnotherToken()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia5@example.org");

        for (var i = 0; i < MagicLinkService.MaxLinksPerEmail; i++)
        {
            await IssueAsync(fixture, member.Email!);
        }

        using (var scope = fixture.Services.CreateScope())
        {
            var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
            var fourth = await magic.IssueAsync(member.Email!);
            Assert.Equal(MagicLinkRequestOutcome.RateLimited, fourth.Outcome);
            Assert.Null(fourth.Token);
        }

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                MagicLinkService.MaxLinksPerEmail,
                await db.MagicLinkTokens.CountAsync(t => t.MemberId == member.Id));
        }
    }

    [Fact]
    public async Task PurgeExpired_RemovesOnlyOldTokens()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "socia9@example.org");

        await IssueAsync(fixture, member.Email!);
        fixture.Time.Advance(TimeSpan.FromDays(8));
        await IssueAsync(fixture, member.Email!);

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

    // El token en claro no esta en ninguna columna de texto de la base de
    // datos, y el transporte recibe el enlace correcto al enviar.
    [Fact]
    public async Task IssuedLink_IsEncryptedInDatabase_AndArrivesDecrypted()
    {
        var settings = AuthFixture.Settings();
        settings["Email:Smtp:Host"] = "smtp.example.org";
        settings["Email:FromAddress"] = "no-reply@example.org";
        using var fixture = new AuthFixture(settings);
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "xifrat@example.org");

        var raw = await SendRequestAsync(fixture, member.Email!);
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

    // El email del enlace sale en catalan si el socio tiene
    // PreferredCulture = ca.
    [Fact]
    public async Task CatalanMember_ReceivesCatalanEmail()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(
            fixture.Services, "socia7@example.org", culture: "ca");

        await SendRequestAsync(fixture, member.Email!);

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

    // Cambiar el email revoca el enlace pendiente.
    [Fact]
    public async Task EmailChange_RevokesPendingLink()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(fixture.Services, "abans@example.org");
        var raw = await IssueAsync(fixture, member.Email!);

        using (var scope = fixture.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var current = await db.Members.SingleAsync(m => m.Id == member.Id);
            var oldStamp = current.SecurityStamp;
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

        using var check = fixture.Services.CreateScope();
        var magic = check.ServiceProvider.GetRequiredService<IMagicLinkService>();
        var result = await magic.ConsumeAsync(raw);
        Assert.False(result.IsValid);
    }

    private static async Task<string> IssueAsync(AuthFixture fixture, string email)
    {
        using var scope = fixture.Services.CreateScope();
        var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
        var issued = await magic.IssueAsync(email);
        Assert.Equal(MagicLinkRequestOutcome.Sent, issued.Outcome);
        return issued.Token!;
    }

    // Pasa por la misma cola que la API: el consumidor emite el token y
    // encola el email con el enlace.
    private static async Task<string> SendRequestAsync(AuthFixture fixture, string email)
    {
        var before = await CountOutboxForAsync(fixture.Services, email);
        var queue = fixture.Services.GetRequiredService<LoginRequestQueue>();
        Assert.True(queue.TryEnqueue(email.ToLowerInvariant()));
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
}
