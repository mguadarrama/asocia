using System.Net;
using Asocia.Core.Email;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Auth;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 034: email obligatorio, cotitular, invitación y estado de acceso.
public sealed class MemberAccessTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static WebApplicationFactory<Program> CreateFactoryWithBaseUrl(
        AsociaWebFactory inner, string baseUrl = "https://associacio.example") =>
        inner.WithWebHostBuilder(builder => builder.UseSetting("Auth:PublicBaseUrl", baseUrl));

    private static Task<int> SeedSecretaryAsync(AsociaWebFactory inner, int number = 1) =>
        MembersTestHelper.SeedMemberAsync(
            inner.Services, email: $"secretaria{number}@example.org", firstName: "Secretaria",
            lastName: "Junta", number: number, roles: AppRole.Secretary);

    private static HttpClient NoRedirectClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Member NewMember(int number, string email = "socia@example.org") =>
        new()
        {
            MemberNumber = number,
            FirstName = "Júlia",
            LastName = "Ferrer Casals",
            Email = email,
            JoinedOn = new DateOnly(2027, 1, 10),
        };

    private static async Task<string> GetWithStatusAsync(
        HttpClient client, int memberId, string url, string statusFilter)
    {
        var request = MembersTestHelper.Authed(HttpMethod.Get, $"{url}?Status={statusFilter}", memberId);
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await MembersTestHelper.ReadHtmlAsync(response);
    }

    // Email obligatorio: ni alta ni edición sin email, ni readmisión.
    [Fact]
    public async Task CreateAsync_WithoutEmail_ThrowsEmailRequired()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var member = NewMember(201);
        member.Email = null;

        var ex = await Assert.ThrowsAsync<MemberValidationException>(() => registry.CreateAsync(member));
        Assert.Contains(ex.Violations, v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailRequired);
    }

    [Fact]
    public async Task CreateAsync_BlankEmail_ThrowsEmailRequired()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var member = NewMember(202);
        member.Email = "   ";

        var ex = await Assert.ThrowsAsync<MemberValidationException>(() => registry.CreateAsync(member));
        Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.EmailRequired);
    }

    [Fact]
    public async Task UpdateAsync_RemovingEmail_ThrowsEmailRequired()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var created = await registry.CreateAsync(NewMember(203));
        var values = NewMember(203);
        values.Email = null;

        var ex = await Assert.ThrowsAsync<MemberValidationException>(
            () => registry.UpdateAsync(created.Id, values));
        Assert.Contains(ex.Violations, v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailRequired);
    }


    [Fact]
    public async Task RejoinAsync_WithoutEmail_ThrowsEmailRequired()
    {
        using var factory = CreateFactory();
        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
            var memberId = await SeedMemberWithoutEmailAsync(
                factory.Services, 205, today.AddDays(-10), LeaveReason.Voluntary);

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.RejoinAsync(memberId, today));
            Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.EmailRequired);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.False((await db.Members.SingleAsync()).IsActive);
        }
    }

    [Fact]
    public async Task PreviewImport_MissingEmailRow_IsError()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn\n"
            + "301;Marta;Puig Soler;socia301@example.org;;;10/01/2027\n"
            + "302;Sense;Correu;;;\n";

        var preview = await registry.PreviewImportAsync(content);

        Assert.Single(preview.ValidRows);
        var error = Assert.Single(preview.ErrorRows);
        Assert.Contains(error.Violations, v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailRequired);
    }

    // Cotitular: se guarda, se recorta, vacío es null, longitud y historial.
    [Fact]
    public async Task CreateAsync_CoHolder_Trims_AndBlankBecomesNull()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var trimmed = await registry.CreateAsync(new Member
        {
            MemberNumber = 211,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi211@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            CoHolderName = "  Maria Roig  ",
        });
        Assert.Equal("Maria Roig", trimmed.CoHolderName);

        var blank = await registry.CreateAsync(new Member
        {
            MemberNumber = 212,
            FirstName = "Anna",
            LastName = "Roig Gil",
            Email = "anna212@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            CoHolderName = "   ",
        });
        Assert.Null(blank.CoHolderName);
    }

    [Fact]
    public async Task CreateAsync_CoHolderTooLong_ThrowsTooLong()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var member = NewMember(213);
        member.CoHolderName = new string('a', 201);

        var ex = await Assert.ThrowsAsync<MemberValidationException>(() => registry.CreateAsync(member));
        Assert.Contains(
            ex.Violations,
            v => v.Field == nameof(Member.CoHolderName) && v.Code == MemberRuleCode.TooLong);
    }

    [Fact]
    public async Task UpdateAsync_CoHolderChange_RecordsHistoryWithoutValues()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var created = await registry.CreateAsync(NewMember(214));
        var values = NewMember(214);
        values.CoHolderName = "Parella";

        var changed = await registry.UpdateAsync(created.Id, values);

        Assert.Contains(nameof(Member.CoHolderName), changed);
        var entry = await db.MemberHistoryEntries.SingleAsync(
            h => h.MemberId == created.Id && h.Kind == MemberHistoryKind.DataChanged);
        Assert.Contains("CoHolderName", entry.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Parella", entry.Details ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task PreviewImport_CoHolderOptionalColumn_RoundTrips()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        const string content =
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;JoinedOn;CoHolderName\n"
            + "221;Marta;Puig Soler;socia221@example.org;;;10/01/2027;Maria Roig\n"
            + "222;Jordi;Vila Roca;soci222@example.org;;;10/01/2027;\n";

        var preview = await registry.PreviewImportAsync(content);
        Assert.Equal(2, preview.ValidRows.Count);
        Assert.Empty(preview.ErrorRows);

        await registry.CommitImportAsync(preview);

        Assert.Equal("Maria Roig", (await db.Members.SingleAsync(m => m.MemberNumber == 221)).CoHolderName);
        Assert.Null((await db.Members.SingleAsync(m => m.MemberNumber == 222)).CoHolderName);
    }


    [Fact]
    public void Export_IncludesCoHolder_AndProtectsFormula()
    {
        var member = new Member
        {
            MemberNumber = 233,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi233@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            CoHolderName = "=SUMA(A1:A2)",
        };
        var text = System.Text.Encoding.UTF8.GetString(MemberCsvExporter.Export([member]));

        Assert.Contains("CoHolderName", text, StringComparison.Ordinal);
        Assert.Contains("'=SUMA(A1:A2)", text, StringComparison.Ordinal);
    }

    // Invitación: cola con prioridad normal, idioma, enlace y sin token.
    [Fact]
    public async Task InviteAsync_EnqueuesNormal_InMemberLanguage_WithLoginLink_AndNoToken()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "convidada@example.org", number: 241,
            firstName: "Laia", lastName: "Ferrer Clos");

        var invitedAt = inner.Time.GetUtcNow().UtcDateTime;
        bool sent;
        using (var scope = factory.Services.CreateScope())
        {
            var invitations = scope.ServiceProvider.GetRequiredService<IMemberInvitationService>();
            sent = await invitations.InviteAsync(memberId);
        }

        Assert.True(sent);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            Assert.Equal(invitedAt, member.InvitedAtUtc);

            var row = await db.OutboxMessages.SingleAsync(m => m.ToAddress == "convidada@example.org");
            Assert.Equal(EmailPriority.Normal, row.Priority);
            Assert.Equal("invitation", row.Category);

            var html = AuthFixture.DecryptBody(factory.Services, row.HtmlBody);
            var textBody = AuthFixture.DecryptBody(factory.Services, row.TextBody);
            Assert.Contains("Te invitamos", row.Subject, StringComparison.Ordinal);
            Assert.Contains("/app/login?email=convidada%40example.org", html, StringComparison.Ordinal);
            Assert.Contains("/app/login?email=convidada%40example.org", textBody, StringComparison.Ordinal);
            Assert.Contains("https://associacio.example/app/privacy", html, StringComparison.Ordinal);
            Assert.DoesNotContain("token=", html, StringComparison.Ordinal);
            Assert.DoesNotContain("token=", textBody, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task InviteAsync_CatalanMember_ReceivesCatalanEmail()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        await SeedSecretaryAsync(inner);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "convidat@example.org", number: 242,
            firstName: "Pau", lastName: "Vidal Rius");
        using (var scope = inner.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(memberId))!.PreferredCulture = "ca";
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMemberInvitationService>().InviteAsync(memberId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Contains("convidem", row.Subject, StringComparison.Ordinal);
            var html = AuthFixture.DecryptBody(factory.Services, row.HtmlBody);
            Assert.Contains("alta al web de socis", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task InviteAsync_WithoutMemberCulture_UsesAssociationLanguage()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        await SeedSecretaryAsync(inner);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "soci@example.org", number: 243,
            firstName: "Josep", lastName: "Roca Vila");
        using (var scope = inner.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.AssociationSettings.Add(
                new Asocia.Core.Settings.AssociationSettings
                {
                    Id = 1,
                    Name = "Associació de Prova",
                    DefaultCulture = "ca",
                    TimeZoneId = "Europe/Madrid",
                    UpdatedAtUtc = inner.Time.GetUtcNow().UtcDateTime,
                });
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMemberInvitationService>().InviteAsync(memberId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Contains("Associació de Prova", row.Subject, StringComparison.Ordinal);
            Assert.Contains("convidem", row.Subject, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task InviteAsync_LeftOrNoEmail_ReturnsFalse_AndEnqueuesNothing()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        await SeedSecretaryAsync(inner);
        var today = DateOnly.FromDateTime(inner.Time.GetUtcNow().UtcDateTime);
        var leftId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "baixa@example.org", number: 244,
            firstName: "Baixa", lastName: "Prova",
            leftOn: today, leaveReason: LeaveReason.Voluntary);
        var noEmailId = await SeedMemberWithoutEmailAsync(inner.Services, number: 245);

        using (var scope = factory.Services.CreateScope())
        {
            var invitations = scope.ServiceProvider.GetRequiredService<IMemberInvitationService>();
            Assert.False(await invitations.InviteAsync(leftId));
            Assert.False(await invitations.InviteAsync(noEmailId));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.OutboxMessages.CountAsync());
            Assert.Null((await db.Members.FindAsync(leftId))!.InvitedAtUtc);
            Assert.Null((await db.Members.FindAsync(noEmailId))!.InvitedAtUtc);
        }
    }

    [Fact]
    public async Task InviteNeverLoggedIn_OnlyInvitesNeverLoggedIn()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        var secretaryId = await SeedSecretaryAsync(inner, number: 90);
        var activeId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "nova@example.org", number: 251,
            firstName: "Nova", lastName: "Socia");
        var loggedId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "activalog@example.org", number: 252,
            firstName: "Activa", lastName: "Logada");
        var today = DateOnly.FromDateTime(inner.Time.GetUtcNow().UtcDateTime);
        var leftId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "baixa2@example.org", number: 253,
            firstName: "Baixa", lastName: "Dos",
            leftOn: today, leaveReason: LeaveReason.Voluntary);
        var noEmailId = await SeedMemberWithoutEmailAsync(inner.Services, number: 254);
        using (var scope = inner.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var now = inner.Time.GetUtcNow().UtcDateTime;
            // La secretaria y el socio logado ya han entrado: no se invitan.
            (await db.Members.FindAsync(secretaryId))!.LastLoginAtUtc = now;
            (await db.Members.FindAsync(loggedId))!.LastLoginAtUtc = now.AddDays(-1);
            await db.SaveChangesAsync();
        }

        int sent;
        using (var scope = factory.Services.CreateScope())
        {
            sent = await scope.ServiceProvider.GetRequiredService<IMemberInvitationService>()
                .InviteNeverLoggedInAsync();
        }

        Assert.Equal(1, sent);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(1, await db.OutboxMessages.CountAsync());
            Assert.NotNull((await db.Members.FindAsync(activeId))!.InvitedAtUtc);
            Assert.Null((await db.Members.FindAsync(loggedId))!.InvitedAtUtc);
            Assert.Null((await db.Members.FindAsync(leftId))!.InvitedAtUtc);
            Assert.Null((await db.Members.FindAsync(noEmailId))!.InvitedAtUtc);
        }
    }

    [Fact]
    public async Task InviteAsync_UsesFakeTime()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        await SeedSecretaryAsync(inner);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "hora@example.org", number: 255,
            firstName: "Hora", lastName: "Prova");

        var expected = new DateTime(2027, 6, 15, 10, 30, 0, DateTimeKind.Utc);
        inner.Time.SetUtcNow(new DateTimeOffset(expected, TimeSpan.Zero));

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IMemberInvitationService>().InviteAsync(memberId);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(expected, (await db.Members.FindAsync(memberId))!.InvitedAtUtc);
        }
    }


    private static async Task<int> SeedMemberWithoutEmailAsync(
        IServiceProvider services,
        int number,
        DateOnly? leftOn = null,
        LeaveReason? leaveReason = null,
        string firstName = "Sense",
        string lastName = "Correu")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var member = new Member
        {
            MemberNumber = number,
            FirstName = firstName,
            LastName = lastName,
            Email = null,
            JoinedOn = new DateOnly(2027, 1, 10),
            LeftOn = leftOn,
            LeaveReason = leaveReason,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return member.Id;
    }
}
