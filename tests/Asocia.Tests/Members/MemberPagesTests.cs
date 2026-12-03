using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

public sealed class MemberPagesTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static Task<int> SeedSecretaryAsync(AsociaWebFactory factory, int number = 1) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: $"secretaria{number}@example.org", firstName: "Secretaria",
            lastName: "Junta", number: number, roles: AppRole.Secretary);

    private static Task<int> SeedJordiAsync(AsociaWebFactory factory, int number, string email) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: email, firstName: "Jordi", lastName: "Vila Roca", number: number);

    private static Dictionary<string, string?> CreateFields(
        int number, string firstName, string lastName, string email, DateOnly joinedOn) =>
        new()
        {
            ["Input.MemberNumber"] = number.ToString(),
            ["Input.FirstName"] = firstName,
            ["Input.LastName"] = lastName,
            ["Input.Email"] = email,
            ["Input.Phone"] = "",
            ["Input.NationalId"] = "",
            ["Input.JoinedOn"] = joinedOn.ToString("yyyy-MM-dd"),
        };

    private static async Task<int> ActiveCountAsync(AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        return await db.Members.CountAsync(m => m.LeftOn == null);
    }

    [Fact]
    public async Task Create_ValidMember_RedirectsToDetails_WithJoinedHistory()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            CreateFields(7, "Júlia", "Ferrer Casals", "socia7@example.org", today));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location?.ToString();
        Assert.StartsWith("/Members/Details/", location, StringComparison.Ordinal);

        var details = await MembersTestHelper.GetStringAsync(client, secretaryId, location!);
        Assert.Contains("Júlia Ferrer Casals", details, StringComparison.Ordinal);
        Assert.Contains("Alta", details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_ProposesNextMemberNumber()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 41);

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members/Create");

        Assert.Contains("value=\"42\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_DuplicateEmail_ShowsValidationError_NotException()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        await SeedJordiAsync(factory, 11, "socia1@example.org");
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            CreateFields(12, "Marta", "Puig Soler", "  SOCIA1@Example.org ", today));
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("ya está registrado", html, StringComparison.Ordinal);
        Assert.Equal(2, await ActiveCountAsync(factory));
    }

    [Fact]
    public async Task Create_DuplicateNumber_ShowsValidationError_NotException()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        await SeedJordiAsync(factory, 11, "socia1@example.org");
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            CreateFields(11, "Marta", "Puig Soler", "otra@example.org", today));
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("número de socio ya existe", html, StringComparison.Ordinal);
        Assert.Equal(2, await ActiveCountAsync(factory));
    }

    [Fact]
    public async Task Create_FutureJoinedOn_ShowsValidationError()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            CreateFields(13, "Marta", "Puig Soler", "nueva@example.org", today.AddDays(1)));
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no puede ser posterior a hoy", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_ChangesFields_RecordsFieldNames_NotValues()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await SeedJordiAsync(factory, 21, "socia1@example.org");
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var fields = CreateFields(21, "Jordina", "Vila Roca", "socia1@example.org", today);
        var response = await MembersTestHelper.PostFormAsync(client, secretaryId, $"/Members/Edit/{memberId}", fields);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var changed = await db.MemberHistoryEntries
            .Where(h => h.MemberId == memberId && h.Kind == MemberHistoryKind.DataChanged)
            .SingleAsync();
        Assert.Contains("FirstName", changed.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Jordina", changed.Details ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leave_ByUnpaidFees_HidesFromActive_ChangesStamp_AddsHistory()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await SeedJordiAsync(factory, 31, "socia1@example.org");

        string stampBefore;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            stampBefore = (await db.Members.FindAsync(memberId))!.SecurityStamp;
        }

        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Leave/{memberId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = today.ToString("yyyy-MM-dd"),
                ["LeaveReason"] = nameof(LeaveReason.UnpaidFees),
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            Assert.Equal(today, member.LeftOn);
            Assert.Equal(LeaveReason.UnpaidFees, member.LeaveReason);
            Assert.NotEqual(stampBefore, member.SecurityStamp);
            Assert.True(
                await db.MemberHistoryEntries.AnyAsync(h => h.MemberId == memberId && h.Kind == MemberHistoryKind.Left));
        }

        var active = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members");
        Assert.DoesNotContain("Vila Roca", active, StringComparison.Ordinal);
        var left = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Status=left");
        Assert.Contains("Vila Roca", left, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leave_LastActiveAdmin_ShowsTranslatedError_AndStaysActive()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var adminId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "admin@example.org", firstName: "Ada", lastName: "Ministra",
            roles: AppRole.Admin);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Leave/{adminId}",
            new Dictionary<string, string?>
            {
                ["LeftOn"] = today.ToString("yyyy-MM-dd"),
                ["LeaveReason"] = nameof(LeaveReason.Voluntary),
            });
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("último administrador activo", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Null((await db.Members.FindAsync(adminId))!.LeftOn);
    }

    [Fact]
    public async Task Rejoin_KeepsNumber_AddsRejoinedHistory()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia1@example.org", firstName: "Jordi", lastName: "Vila Roca",
            number: 32, leftOn: today.AddDays(-10), leaveReason: LeaveReason.Voluntary);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Rejoin/{memberId}",
            new Dictionary<string, string?> { ["NewJoinedOn"] = today.ToString("yyyy-MM-dd") });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(memberId))!;
        Assert.Null(member.LeftOn);
        Assert.Null(member.LeaveReason);
        Assert.Equal(32, member.MemberNumber);
        Assert.True(
            await db.MemberHistoryEntries.AnyAsync(h => h.MemberId == memberId && h.Kind == MemberHistoryKind.Rejoined));
    }

    [Fact]
    public async Task CreateEditAndDetails_DoNotShowRemovedFields()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var memberId = await SeedJordiAsync(factory, 34, "socia2@example.org");

        var create = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members/Create");
        var edit = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Edit/{memberId}");
        var details = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");

        foreach (var html in new[] { create, edit, details })
        {
            Assert.DoesNotContain("Fecha de nacimiento", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Dirección", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Input.BirthDate", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Input.Address", html, StringComparison.Ordinal);
        }

        // El alta sigue funcionando sin esos campos.
        var created = await MembersTestHelper.PostFormAsync(
            client, secretaryId, "/Members/Create",
            CreateFields(35, "Nova", "Socia", "nova35@example.org", today));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
    }

    [Fact]
    public async Task Treasurer_CanViewListAndDetails_ButCannotManage()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tesorero@example.org", firstName: "Tresorer",
            lastName: "Junta", roles: AppRole.Treasurer);
        var memberId = await SeedJordiAsync(factory, 33, "socia1@example.org");

        var list = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Members");
        Assert.Contains("Vila Roca", list, StringComparison.Ordinal);
        Assert.DoesNotContain("Nueva alta", list, StringComparison.Ordinal);

        var details = await MembersTestHelper.GetStringAsync(client, treasurerId, $"/Members/Details/{memberId}");
        Assert.Contains("Vila Roca", details, StringComparison.Ordinal);
        Assert.DoesNotContain("Editar", details, StringComparison.Ordinal);

        foreach (var url in new[] { "/Members/Create", $"/Members/Edit/{memberId}", $"/Members/Leave/{memberId}", "/Members/Import" })
        {
            var response = await MembersTestHelper.SendAsync(client, HttpMethod.Get, url, treasurerId);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task PlainMember_GetsForbidden_OnMembers()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var plainId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socio@example.org", firstName: "Socio", lastName: "Raso");

        var response = await MembersTestHelper.SendAsync(client, HttpMethod.Get, "/Members", plainId);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Menu_ShowsMembers_ToBoard_HidesFromPlainMember()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var treasurerId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tesorero@example.org", firstName: "Tresorer",
            lastName: "Junta", roles: AppRole.Treasurer);
        var plainId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socio@example.org", firstName: "Socio", lastName: "Raso");

        var boardHome = await MembersTestHelper.GetStringAsync(client, treasurerId, "/Index");
        Assert.Contains("Socios", boardHome, StringComparison.Ordinal);

        var plainHome = await MembersTestHelper.GetStringAsync(client, plainId, "/Index");
        Assert.DoesNotContain("Socios", plainHome, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_FindsByNameEmailAndNumber()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 50);
        await SeedJordiAsync(factory, 51, "jordi@example.org");

        var byName = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=Vila");
        Assert.Contains("Vila Roca", byName, StringComparison.Ordinal);

        var byEmail = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=JORDI@EXAMPLE.ORG");
        Assert.Contains("Vila Roca", byEmail, StringComparison.Ordinal);

        var byNumber = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=51");
        Assert.Contains("Vila Roca", byNumber, StringComparison.Ordinal);

        var missing = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=Inexistente");
        Assert.DoesNotContain("Vila Roca", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_ColumnsAppearInOrder_AliasNameEmailPhoneActions()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await SeedJordiAsync(factory, 11, "socia1@example.org");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.Alias = "Parella Pere";
            member.Phone = "600111222";
            await db.SaveChangesAsync();
        }

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members");

        var alias = html.IndexOf("<th>Alias</th>", StringComparison.Ordinal);
        var name = html.IndexOf("<th>Nombre</th>", StringComparison.Ordinal);
        var email = html.IndexOf("<th>Email</th>", StringComparison.Ordinal);
        var phone = html.IndexOf("<th>Teléfono</th>", StringComparison.Ordinal);
        var actions = html.IndexOf("<th>Acciones</th>", StringComparison.Ordinal);
        Assert.True(
            alias >= 0 && name > alias && email > name && phone > email && actions > phone,
            "Las cabeceras no aparecen en el orden Alias, Nombre, Email, Teléfono y Acciones.");
        Assert.Contains("Parella Pere", html, StringComparison.Ordinal);
        Assert.Contains("600111222", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<th>Número</th>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<th>Estado</th>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<th>Alta</th>", html, StringComparison.Ordinal);
        Assert.Contains($"/Members/Details/{memberId}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_OrdersByAlias_NullsLast_ThenByFullName()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 40);
        var annaId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "anna@example.org", firstName: "Anna", lastName: "Roca Puig", number: 41);
        var martaId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "marta@example.org", firstName: "Marta", lastName: "Roca Puig", number: 42);
        var zetaId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "zeta@example.org", firstName: "Zeta", lastName: "Casas", number: 43);
        var quimId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "quim@example.org", firstName: "Quim", lastName: "Sol Vidal", number: 44);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(annaId))!.Alias = "Parella";
            (await db.Members.FindAsync(martaId))!.Alias = "Parella";
            (await db.Members.FindAsync(zetaId))!.Alias = "Tieta";
            await db.SaveChangesAsync();
        }

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members");

        var anna = html.IndexOf($"/Members/Details/{annaId}", StringComparison.Ordinal);
        var marta = html.IndexOf($"/Members/Details/{martaId}", StringComparison.Ordinal);
        var zeta = html.IndexOf($"/Members/Details/{zetaId}", StringComparison.Ordinal);
        var quim = html.IndexOf($"/Members/Details/{quimId}", StringComparison.Ordinal);
        var secretary = html.IndexOf($"/Members/Details/{secretaryId}", StringComparison.Ordinal);
        Assert.True(
            anna >= 0 && marta > anna && zeta > marta && quim > zeta && secretary > quim,
            "La lista no está ordenada por alias (los socios sin alias al final) y después por nombre completo.");
    }

    [Fact]
    public async Task List_RendersInCatalan_WithCatalanCookie()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        await SeedJordiAsync(factory, 52, "jordi@example.org");

        var request = MembersTestHelper.Authed(HttpMethod.Get, "/Members", secretaryId);
        request.Headers.Add("Cookie", ".AspNetCore.Culture=c=ca|uic=ca");
        var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var html = await MembersTestHelper.ReadHtmlAsync(response);

        Assert.Contains("Socis", html, StringComparison.Ordinal);
        Assert.Contains("Nova alta", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Nueva alta", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_OrdersAliases_Naturally_DigitsAsNumbers()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 60);
        var tenId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "deu@example.org", firstName: "Deu", lastName: "Exemple", number: 61);
        var twoId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "dos@example.org", firstName: "Dos", lastName: "Exemple", number: 62);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            (await db.Members.FindAsync(tenId))!.Alias = "10/1";
            (await db.Members.FindAsync(twoId))!.Alias = "2/1";
            await db.SaveChangesAsync();
        }

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members");

        var two = html.IndexOf($"/Members/Details/{twoId}", StringComparison.Ordinal);
        var ten = html.IndexOf($"/Members/Details/{tenId}", StringComparison.Ordinal);
        Assert.True(
            two >= 0 && ten > two,
            "«2/1» tiene que aparecer antes que «10/1» (orden natural, no como texto).");
    }

    [Fact]
    public async Task Details_LeftMember_ShowsLeftDate_AndReason()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 70);
        var leftId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "baixa@example.org", firstName: "Joan", lastName: "Baixa Cas",
            number: 71, leftOn: new DateOnly(2027, 2, 10), leaveReason: LeaveReason.Voluntary);

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{leftId}");

        Assert.Contains("Fecha de baja", html, StringComparison.Ordinal);
        Assert.Contains("2027", html, StringComparison.Ordinal);
        Assert.Contains("Motivo de la baja", html, StringComparison.Ordinal);
        Assert.Contains("Voluntaria", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Details_ActiveMember_ShowsLeftDatePlaceholder()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory, number: 80);
        var activeId = await SeedJordiAsync(factory, 81, "actiu@example.org");

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{activeId}");

        Assert.Contains("Fecha de baja", html, StringComparison.Ordinal);
        Assert.Contains("—", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Motivo de la baja", html, StringComparison.Ordinal);
    }
}
