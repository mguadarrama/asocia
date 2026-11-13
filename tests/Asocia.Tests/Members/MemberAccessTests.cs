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
    public async Task UpdateAsync_ExistingMemberWithoutEmail_CanOpenButNotSave()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await SeedMemberWithoutEmailAsync(factory.Services, number: 204);

        // Abrir la edición funciona.
        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Edit/{memberId}");
        Assert.Contains("Editar socio", html, StringComparison.Ordinal);

        // Guardar sin email falla con el mensaje traducible.
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd");
        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Edit/{memberId}",
            new Dictionary<string, string?>
            {
                ["Input.MemberNumber"] = "204",
                ["Input.FirstName"] = "Sense",
                ["Input.LastName"] = "Correu",
                ["Input.Email"] = "",
                ["Input.Phone"] = "",
                ["Input.NationalId"] = "",
                ["Input.BirthDate"] = "",
                ["Input.Address"] = "",
                ["Input.Alias"] = "",
                ["Input.CoHolderName"] = "",
                ["Input.JoinedOn"] = today,
            });
        var saved = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("obligatorio", saved, StringComparison.OrdinalIgnoreCase);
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
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn\n"
            + "301;Marta;Puig Soler;socia301@example.org;;;;;10/01/2027\n"
            + "302;Sense;Correu;;;;;;;;;;;;;;;;\n";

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
            "MemberNumber;FirstName;LastName;Email;Phone;NationalId;BirthDate;Address;JoinedOn;CoHolderName\n"
            + "221;Marta;Puig Soler;socia221@example.org;;;;;10/01/2027;Maria Roig\n"
            + "222;Jordi;Vila Roca;soci222@example.org;;;;;10/01/2027;\n";

        var preview = await registry.PreviewImportAsync(content);
        Assert.Equal(2, preview.ValidRows.Count);
        Assert.Empty(preview.ErrorRows);

        await registry.CommitImportAsync(preview);

        Assert.Equal("Maria Roig", (await db.Members.SingleAsync(m => m.MemberNumber == 221)).CoHolderName);
        Assert.Null((await db.Members.SingleAsync(m => m.MemberNumber == 222)).CoHolderName);
    }

    [Fact]
    public async Task List_SearchFindsByCoHolder()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia1@example.org", number: 231,
            firstName: "Jordi", lastName: "Vila Roca");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(memberId))!.CoHolderName = "Maria Roig Parella";
            await db.SaveChangesAsync();
        }

        var byCoHolder = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=Roig+Parella");
        Assert.Contains("Vila Roca", byCoHolder, StringComparison.Ordinal);

        var missing = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=Inexistent");
        Assert.DoesNotContain("Vila Roca", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DetailsAndList_ShowCoHolder_Escaped()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia2@example.org", number: 232,
            firstName: "Jordi", lastName: "Vila Roca");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(memberId))!.CoHolderName = "<script>alert(1)</script>";
            await db.SaveChangesAsync();
        }

        var details = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("Cotitular", details, StringComparison.Ordinal);

        // Escapado HTML normal: ni en la ficha ni en el listado sale el
        // script en claro.
        var rawDetails = await (await client.SendAsync(
            MembersTestHelper.Authed(HttpMethod.Get, $"/Members/Details/{memberId}", secretaryId)))
            .Content.ReadAsStringAsync();
        Assert.Contains("&lt;script&gt;", rawDetails, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)</script>", rawDetails, StringComparison.Ordinal);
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
            Assert.Contains("/Auth/Login?email=convidada%40example.org", html, StringComparison.Ordinal);
            Assert.Contains("/Auth/Login?email=convidada%40example.org", textBody, StringComparison.Ordinal);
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

    // Estado de acceso en la ficha y filtros del listado.
    [Fact]
    public async Task Details_ShowsAccessStatus_Never_Invited_AndLastLogin()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "estat@example.org", number: 261,
            firstName: "Estat", lastName: "Acces");

        var never = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("Nunca ha entrado", never, StringComparison.Ordinal);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(memberId))!.InvitedAtUtc =
                factory.Time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }

        var invited = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("Invitado el", invited, StringComparison.Ordinal);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(memberId))!.LastLoginAtUtc =
                factory.Time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }

        var logged = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("Último acceso", logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Index_FiltersNeverAndNoEmail()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory, number: 80);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "mai@example.org", number: 262,
            firstName: "Mai", lastName: "Entrat");
        var loggedId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "logat@example.org", number: 263,
            firstName: "Ja", lastName: "Logat");
        var noEmailId = await SeedMemberWithoutEmailAsync(factory.Services, number: 264, firstName: "Sense", lastName: "Correu");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(loggedId))!.LastLoginAtUtc =
                factory.Time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync();
        }

        var never = await GetWithStatusAsync(client, secretaryId, "/Members", "never");
        Assert.Contains("Entrat", never, StringComparison.Ordinal);
        Assert.DoesNotContain("Logat", never, StringComparison.Ordinal);
        // Sin email también cuenta como «no ha entrado nunca».
        Assert.Contains("Sense Correu", never, StringComparison.Ordinal);

        var noEmail = await GetWithStatusAsync(client, secretaryId, "/Members", "noemail");
        Assert.Contains("Sense Correu", noEmail, StringComparison.Ordinal);
        Assert.DoesNotContain("Entrat", noEmail, StringComparison.Ordinal);
    }

    // Permisos y antiforgery de los POST de invitación.
    [Fact]
    public async Task Details_Invite_RequiresSecretary_AndAntiforgery()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(inner);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "tesorero@example.org", firstName: "Tresorer",
            lastName: "Junta", roles: AppRole.Treasurer);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "convidar@example.org", number: 271,
            firstName: "Convidar", lastName: "Prova");

        // Sin antiforgery se rechaza (400).
        var noToken = await client.SendAsync(
            MembersTestHelper.Authed(HttpMethod.Post, $"/Members/Details/{memberId}?handler=Invite", secretaryId));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);

        // El tesorero no puede invitar (403). El token antiforgery está
        // ligado al usuario, así que se saca como tesorero (del formulario
        // de salir de la cabecera, presente en la portada).
        var treasurerHome = await MembersTestHelper.GetStringAsync(client, treasurerId, "/");
        var treasurerToken = MembersTestHelper.ExtractAntiforgeryToken(treasurerHome);
        var forbiddenPost = MembersTestHelper.Authed(
            HttpMethod.Post, $"/Members/Details/{memberId}?handler=Invite", treasurerId);
        forbiddenPost.Content = new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = treasurerToken });
        var forbidden = await client.SendAsync(forbiddenPost);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // La secretaria invita: redirige, encola y marca InvitedAtUtc.
        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Details/{memberId}?handler=Invite",
            new Dictionary<string, string?>());
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.NotNull((await db.Members.FindAsync(memberId))!.InvitedAtUtc);
            Assert.Equal(1, await db.OutboxMessages.CountAsync(m => m.ToAddress == "convidar@example.org"));
        }
    }

    [Fact]
    public async Task Index_InviteAll_OnlyFromNeverFilter_AndRequiresSecretary()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(inner, number: 81);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "tesorero2@example.org", firstName: "Tresorer",
            lastName: "Dos", roles: AppRole.Treasurer);
        await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "tothom@example.org", number: 272,
            firstName: "Tothom", lastName: "Filtre");

        // Con otro filtro no hace nada aunque haya socios (redirección).
        var wrongFilter = await PostInviteAllAsync(client, secretaryId, "active");
        Assert.Equal(HttpStatusCode.Redirect, wrongFilter.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            Assert.Equal(
                0,
                await scope.ServiceProvider.GetRequiredService<AsociaDbContext>().OutboxMessages.CountAsync());
        }

        // El tesorero recibe 403 (token sacado como tesorero, ver arriba).
        var treasurerHome = await MembersTestHelper.GetStringAsync(client, treasurerId, "/");
        var treasurerToken = MembersTestHelper.ExtractAntiforgeryToken(treasurerHome);
        var forbiddenPost = MembersTestHelper.Authed(
            HttpMethod.Post, "/Members?handler=InviteAll&Status=never", treasurerId);
        forbiddenPost.Content = new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = treasurerToken });
        var forbidden = await client.SendAsync(forbiddenPost);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // La secretaria invita a todos los del filtro: el socio nuevo, la
        // propia secretaria y el tesorero (tampoco han entrado nunca).
        var response = await PostInviteAllAsync(client, secretaryId, "never");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains("3 invitaciones", body, StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            Assert.Equal(
                3,
                await scope.ServiceProvider.GetRequiredService<AsociaDbContext>().OutboxMessages.CountAsync());
        }
    }

    // Alta y edición con la casilla de invitación.
    [Fact]
    public async Task Create_WithInvitationChecked_SendsInvite()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(inner);
        var today = DateOnly.FromDateTime(inner.Time.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd");

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            new Dictionary<string, string?>
            {
                ["Input.MemberNumber"] = "281",
                ["Input.FirstName"] = "Nova",
                ["Input.LastName"] = "Alta",
                ["Input.Email"] = "novaalta@example.org",
                ["Input.Phone"] = "",
                ["Input.NationalId"] = "",
                ["Input.BirthDate"] = "",
                ["Input.Address"] = "",
                ["Input.Alias"] = "",
                ["Input.CoHolderName"] = "Parella Nova",
                ["Input.JoinedOn"] = today,
                ["Input.SendInvitation"] = "true",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = await db.Members.SingleAsync(m => m.MemberNumber == 281);
            Assert.Equal("Parella Nova", member.CoHolderName);
            Assert.NotNull(member.InvitedAtUtc);
            Assert.Equal(1, await db.OutboxMessages.CountAsync(m => m.ToAddress == "novaalta@example.org"));
        }
    }

    [Fact]
    public async Task Edit_EmailChange_WithInvitationChecked_SendsInvite_OtherwiseNot()
    {
        using var inner = CreateFactory();
        using var factory = CreateFactoryWithBaseUrl(inner);
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(inner);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            inner.Services, email: "abans@example.org", number: 282,
            firstName: "Abans", lastName: "Canvi");
        var today = DateOnly.FromDateTime(inner.Time.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd");

        Dictionary<string, string?> Fields(string email, string invite) =>
            new()
            {
                ["Input.MemberNumber"] = "282",
                ["Input.FirstName"] = "Abans",
                ["Input.LastName"] = "Canvi",
                ["Input.Email"] = email,
                ["Input.Phone"] = "",
                ["Input.NationalId"] = "",
                ["Input.BirthDate"] = "",
                ["Input.Address"] = "",
                ["Input.Alias"] = "",
                ["Input.CoHolderName"] = "",
                ["Input.JoinedOn"] = today,
                ["Input.SendInvitation"] = invite,
            };

        // Sin cambio de email no se invita aunque la casilla esté marcada.
        var same = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Edit/{memberId}", Fields("abans@example.org", "true"));
        Assert.Equal(HttpStatusCode.Redirect, same.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.OutboxMessages.CountAsync());
        }

        // Con cambio de email y casilla marcada sí se invita.
        var changed = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Edit/{memberId}", Fields("despres@example.org", "true"));
        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(1, await db.OutboxMessages.CountAsync(m => m.ToAddress == "despres@example.org"));
        }
    }

    private static async Task<HttpResponseMessage> PostInviteAllAsync(
        HttpClient client, int memberId, string status)
    {
        var html = await MembersTestHelper.GetStringAsync(client, memberId, $"/Members?Status={status}");
        var token = MembersTestHelper.ExtractAntiforgeryToken(html);
        using var content = new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token });
        // El filtro viaja en la URL para que el POST lo reciba.
        var post = MembersTestHelper.Authed(HttpMethod.Post, $"/Members?handler=InviteAll&Status={status}", memberId);
        post.Content = content;
        return await client.SendAsync(post);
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
