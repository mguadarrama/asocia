using System.Net;
using Asocia.Core.Auth;
using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Auth;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Supresión de datos (RGPD): la ficha queda como «Exsocio nº X», se borran
// los datos personales, alias, roles y avisos pendientes, y la contabilidad
// se conserva.
public sealed class MemberAnonymizationTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private sealed record Seed(int MemberId, int AdminId, string OldEmail, string NationalId);

    private static async Task<Seed> SeedAsync(AsociaWebFactory factory, bool active = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var now = factory.Time.GetUtcNow().UtcDateTime;

        var admin = TestData.Member(email: "admin@example.org", firstName: "Ada", lastName: "Ministra");
        admin.MemberNumber = 900;
        var member = TestData.Member(
            email: "baixa@example.org",
            firstName: "Jordi",
            lastName: "Vila Roca",
            joinedOn: today.AddYears(-10));
        member.MemberNumber = 901;
        member.Phone = "600999888";
        member.NationalId = "00000000T";
        member.Alias = "Parella Inventada";
        member.CoHolderName = "Cotitular Inventat";
        member.Notes = "Nota personal inventada";
        member.InvitedAtUtc = now.AddDays(-3);
        member.LastLoginAtUtc = now.AddDays(-1);
        if (!active)
        {
            // Bien pasada la retención configurada abajo: este seed prueba la
            // anonimización normal, sin la marca de petición del exsocio.
            member.LeftOn = today.AddYears(-6);
            member.LeaveReason = LeaveReason.Deceased;
        }

        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();

        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new Asocia.Core.Settings.AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = 5;
        await db.SaveChangesAsync();
        scope.ServiceProvider
            .GetRequiredService<Asocia.Core.Settings.IAssociationSettingsProvider>()
            .Invalidate();
        db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
        db.MemberRoles.Add(TestData.Role(member.Id, AppRole.Treasurer));
        db.MemberPayerAliases.Add(new MemberPayerAlias { MemberId = member.Id, Text = "Parella Inventada" });

        var feeType = TestData.FeeType(name: "Cuota inventada");
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        var charge = TestData.FeeCharge(member.Id, feeType.Id, amount: 60);
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();
        var payment = TestData.FeePayment(charge.Id, 60);
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();

        // Movimiento del banco con el nombre del socio en el concepto: es
        // el justificante original y no se reescribe.
        var account = TestData.BankAccount();
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();
        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments-inventats.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = now,
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();
        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = today.AddDays(-12),
            ValueDate = today.AddDays(-12),
            Movement = "TRANSF AL SEU FAVOR",
            Details = "JORDI VILA ROCA",
            Amount = 60,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Matched,
        };
        db.BankTransactions.Add(transaction);
        await db.SaveChangesAsync();
        payment.BankTransactionId = transaction.Id;
        await db.SaveChangesAsync();

        db.OutboxMessages.Add(new OutboxMessage
        {
            ToAddress = member.Email!,
            ToName = member.FullName,
            Subject = "Invitación inventada",
            HtmlBody = "cuerpo cifrado de prueba",
            TextBody = "cuerpo de prueba",
            Priority = EmailPriority.Normal,
            Status = OutboxStatus.Pending,
            NotBeforeUtc = now,
            CreatedAtUtc = now,
            Category = "invitation",
        });
        // Un email ya enviado: también lleva la dirección del socio y se
        // borra, porque no es un registro contable.
        db.OutboxMessages.Add(new OutboxMessage
        {
            ToAddress = member.Email!,
            ToName = member.FullName,
            Subject = "Aviso enviado inventado",
            HtmlBody = "cuerpo cifrado de prueba",
            TextBody = "cuerpo de prueba",
            Priority = EmailPriority.Normal,
            Status = OutboxStatus.Sent,
            NotBeforeUtc = now.AddDays(-2),
            CreatedAtUtc = now.AddDays(-2),
            SentAtUtc = now.AddDays(-2),
            Category = "notice",
        });
        db.MagicLinkTokens.Add(new MagicLinkToken
        {
            MemberId = member.Id,
            TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(15),
        });
        await db.SaveChangesAsync();

        return new Seed(member.Id, admin.Id, member.Email!, member.NationalId!);
    }

    private static async Task<MemberAnonymizationException> AnonymizeAsync(
        AsociaWebFactory factory, int memberId, int adminId)
    {
        using var scope = factory.Services.CreateScope();
        var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
        return await Assert.ThrowsAsync<MemberAnonymizationException>(
            () => anonymizer.AnonymizeAsync(memberId, adminId));
    }

    [Fact]
    public async Task Anonymize_ErasesPersonalData_AndKeepsAccounting()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.AsNoTracking().SingleAsync(m => m.Id == seed.MemberId);

            Assert.Equal(MemberAnonymizer.AnonymizedFirstName, member.FirstName);
            Assert.Equal(MemberAnonymizer.AnonymizedLastName(901), member.LastName);
            Assert.Equal("Exsocio nº 901", member.FullName);
            Assert.Equal(MemberAnonymizer.AnonymousEmail(seed.MemberId), member.Email);
            Assert.Null(member.Alias);
            Assert.Null(member.Phone);
            Assert.Null(member.NationalId);
            Assert.Null(member.Notes);
            Assert.Null(member.CoHolderName);
            Assert.Null(member.InvitedAtUtc);
            Assert.Null(member.LastLoginAtUtc);
            Assert.Null(member.LeaveReason);
            Assert.NotNull(member.AnonymizedAtUtc);

            Assert.Equal(0, await db.MemberPayerAliases.CountAsync(a => a.MemberId == seed.MemberId));
            Assert.Equal(0, await db.MemberRoles.CountAsync(r => r.MemberId == seed.MemberId));
            Assert.Equal(0, await db.OutboxMessages.CountAsync(o => o.ToAddress == seed.OldEmail));
            Assert.Equal(0, await db.MagicLinkTokens.CountAsync(t => t.MemberId == seed.MemberId));

            // La contabilidad se conserva.
            var charge = await db.FeeCharges.SingleAsync(c => c.MemberId == seed.MemberId);
            Assert.Equal(60, charge.Amount);
            var payment = await db.FeePayments.SingleAsync(p => p.FeeChargeId == charge.Id);
            Assert.Equal(60, payment.Amount);
            var transaction = await db.BankTransactions.SingleAsync();
            Assert.Equal(payment.BankTransactionId, transaction.Id);
            // El texto original del banco se conserva tal cual.
            Assert.Equal("JORDI VILA ROCA", transaction.Details);

            var history = await db.MemberHistoryEntries
                .Where(h => h.MemberId == seed.MemberId)
                .ToListAsync();
            var entry = Assert.Single(history);
            Assert.Equal(MemberHistoryKind.Anonymized, entry.Kind);
            // El historial no guarda el nombre de quien lo hizo: solo su id.
            Assert.Null(entry.Details);
            Assert.Equal(seed.AdminId, entry.ByMemberId);
        }
    }

    [Fact]
    public async Task Anonymize_LeavesNoOldPersonalData_InAnyTextColumn()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            await AssertNoTextColumnContainsAsync(db, seed.OldEmail);
            await AssertNoTextColumnContainsAsync(db, seed.NationalId);
            await AssertNoTextColumnContainsAsync(db, "600999888");
            await AssertNoTextColumnContainsAsync(db, "Carrer Inventat 9");
            await AssertNoTextColumnContainsAsync(db, "Parella Inventada");
            await AssertNoTextColumnContainsAsync(db, "Cotitular Inventat");
            await AssertNoTextColumnContainsAsync(db, "Nota personal inventada");
        }
    }

    [Fact]
    public async Task Anonymize_ActiveMember_IsRejected()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory, active: true);

        var error = await AnonymizeAsync(factory, seed.MemberId, seed.AdminId);

        Assert.Equal(MemberAnonymizationError.NotLeft, error.Error);
    }

    [Fact]
    public async Task Anonymize_AlreadyAnonymized_IsRejected()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId);
        }

        var error = await AnonymizeAsync(factory, seed.MemberId, seed.AdminId);
        Assert.Equal(MemberAnonymizationError.AlreadyAnonymized, error.Error);
    }

    [Fact]
    public async Task Page_OnlyAdminCanAnonymize_SecretaryGetsForbidden()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);
        var secretaryId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", firstName: "Secretaria",
            lastName: "Junta", number: 902, roles: AppRole.Secretary);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Details/{seed.MemberId}?handler=Anonymize",
            new Dictionary<string, string?> { ["confirmation"] = "901" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Page_WithoutAntiforgery_IsRejected()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);

        var request = MembersTestHelper.Authed(
            HttpMethod.Post, $"/Members/Details/{seed.MemberId}?handler=Anonymize", seed.AdminId);
        request.Content = new FormUrlEncodedContent(
            new Dictionary<string, string> { ["confirmation"] = "901" });
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Page_WrongNumber_DoesNotAnonymize()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);

        var response = await MembersTestHelper.PostFormAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}?handler=Anonymize",
            new Dictionary<string, string?> { ["confirmation"] = "7" });
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("El número no coincide", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null((await db.Members.FindAsync(seed.MemberId))!.AnonymizedAtUtc);
    }

    [Fact]
    public async Task Page_CorrectNumber_Anonymizes_AndShowsBadge()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var seed = await SeedAsync(factory);

        var response = await MembersTestHelper.PostFormAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}?handler=Anonymize",
            new Dictionary<string, string?> { ["confirmation"] = "901" });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var html = await MembersTestHelper.GetStringAsync(
            client, seed.AdminId, $"/Members/Details/{seed.MemberId}");
        Assert.Contains("Exsocio nº 901", html, StringComparison.Ordinal);
        Assert.Contains("Anonimizado", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Editar", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnonymizedMember_CannotSignIn_WithOldLinkOrOldSession()
    {
        using var fixture = new AuthFixture(AuthFixture.Settings());
        var member = await AuthFixture.AddMemberAsync(
            fixture.Services, "baixa@example.org", role: AppRole.Admin);
        var admin = await AuthFixture.AddMemberAsync(
            fixture.Services, "admin@example.org", role: AppRole.Admin);

        await SignInAsync(fixture, member.Email!);
        var before = await fixture.Client.GetAsync("/Email/Outbox");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        string pendingToken;
        using (var scope = fixture.Services.CreateScope())
        {
            var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
            var issued = await magic.IssueAsync(member.Email!);
            Assert.Equal(MagicLinkRequestOutcome.Sent, issued.Outcome);
            pendingToken = issued.Token!;

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.Members.SingleAsync(m => m.Id == member.Id);
            row.LeftOn = DateOnly.FromDateTime(fixture.Time.GetUtcNow().UtcDateTime);
            row.LeaveReason = LeaveReason.Voluntary;
            await db.SaveChangesAsync();
        }

        using (var scope = fixture.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            // Derecho de supresión: el exsocio acaba de darse de baja y pide
            // que se borren sus datos.
            await anonymizer.AnonymizeAsync(member.Id, admin.Id, atMemberRequest: true);
        }

        // La sesión anterior caduca en la siguiente validación (5 minutos).
        fixture.Time.Advance(TimeSpan.FromMinutes(6));
        var after = await fixture.Client.GetAsync("/Email/Outbox");
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);
        Assert.Contains("/Auth/Login", after.Headers.Location?.ToString() ?? "", StringComparison.Ordinal);

        using (var scope = fixture.Services.CreateScope())
        {
            var magic = scope.ServiceProvider.GetRequiredService<IMagicLinkService>();
            var oldLink = await magic.ValidateAsync(pendingToken);
            Assert.False(oldLink.IsValid);
            Assert.Equal(MagicLinkFailure.NotFound, oldLink.Failure);

            var anonymous = await magic.IssueAsync(MemberAnonymizer.AnonymousEmail(member.Id));
            Assert.Equal(MagicLinkRequestOutcome.Unknown, anonymous.Outcome);
        }
    }

    private static async Task SignInAsync(AuthFixture fixture, string email)
    {
        var token = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, "/Auth/Login");
        var post = await AuthFixture.PostFormAsync(
            fixture.Client,
            "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = email },
            token);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);

        await AuthFixture.WaitForOutboxAsync(fixture.Services, email, 1);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var row = await db.OutboxMessages
            .Where(m => m.ToAddress == email)
            .OrderByDescending(m => m.Id)
            .FirstAsync();
        var html = AuthFixture.DecryptBody(fixture.Services, row.HtmlBody);
        var raw = AuthFixture.ExtractTokenFromOutbox(html);

        var get = await fixture.Client.GetAsync("/Auth/Verify?token=" + Uri.EscapeDataString(raw));
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        var location = get.Headers.Location?.ToString() ?? "";
        var formToken = await AuthFixture.AntiforgeryTokenAsync(fixture.Client, location);
        var login = await AuthFixture.PostFormAsync(
            fixture.Client, location, new Dictionary<string, string>(), formToken);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
    }

    private static async Task AssertNoTextColumnContainsAsync(AsociaDbContext db, string value)
    {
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
