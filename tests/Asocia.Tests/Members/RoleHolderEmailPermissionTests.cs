using System.Net;
using System.Text.RegularExpressions;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 058: el email es la llave del login. Un secretario (o el
// presidente) puede editar la ficha de cualquiera, pero cambiar el email de
// una persona con cargo (Treasurer, Secretary, President o Admin) queda
// reservado al Admin. Los tests usan datos inventados.
public sealed class RoleHolderEmailPermissionTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private const int Number = 401;

    private static async Task<int> SeedSecretaryAsync(AsociaWebFactory factory) =>
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "secretaria@example.org", number: 1,
            firstName: "Secretaria", lastName: "Junta", roles: AppRole.Secretary);

    private static async Task<int> SeedTreasurerAsync(AsociaWebFactory factory) =>
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "tresorera@example.org", number: 402,
            firstName: "Tresorer", lastName: "Amb Carrec", roles: AppRole.Treasurer);

    private static async Task<int> SeedPlainMemberAsync(AsociaWebFactory factory) =>
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia@example.org", number: 403,
            firstName: "Socia", lastName: "Sense Carrec");

    private static Dictionary<string, string?> EditFields(
        AsociaWebFactory factory, string email, string firstName = "Tresorer")
    {
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        return new()
        {
            ["Input.MemberNumber"] = Number.ToString(),
            ["Input.FirstName"] = firstName,
            ["Input.LastName"] = "Amb Carrec",
            ["Input.Email"] = email,
            ["Input.Phone"] = "",
            ["Input.NationalId"] = "",
            ["Input.Alias"] = "",
            ["Input.CoHolderName"] = "",
            ["Input.JoinedOn"] = today.ToString("yyyy-MM-dd"),
            ["Input.SendInvitation"] = "false",
        };
    }

    [Fact]
    public async Task Secretary_EditRoleHolder_SeesEmailReadOnly_WithTranslatedNotice()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var treasurerId = await SeedTreasurerAsync(factory);

        var html = await MembersTestHelper.GetStringAsync(
            client, secretaryId, $"/Members/Edit/{treasurerId}");

        var emailInput = Regex.Match(html, "<input[^>]*Input_Email[^>]*>").Value;
        Assert.False(string.IsNullOrEmpty(emailInput), "No se encontro el campo de email.");
        Assert.Contains("readonly", emailInput, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "El correo es la llave de acceso", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Secretary_PostsNewEmailForRoleHolder_IsRejected_AndNothingChanges()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var treasurerId = await SeedTreasurerAsync(factory);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Edit/{treasurerId}",
            EditFields(factory, "secuestrada@example.org"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await MembersTestHelper.ReadHtmlAsync(response);
        Assert.Contains(
            "Solo un administrador puede cambiar el correo", html, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(treasurerId))!;
        Assert.Equal("tresorera@example.org", member.Email);
        Assert.False(await db.MemberHistoryEntries.AnyAsync(
            h => h.MemberId == treasurerId && h.Kind == MemberHistoryKind.DataChanged));
    }

    [Fact]
    public async Task Secretary_CanStillEditOtherFieldsOfRoleHolder()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var treasurerId = await SeedTreasurerAsync(factory);

        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Edit/{treasurerId}",
            EditFields(factory, "tresorera@example.org", firstName: "Tresorera"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var member = (await db.Members.FindAsync(treasurerId))!;
        Assert.Equal("Tresorera", member.FirstName);
        Assert.Equal("tresorera@example.org", member.Email);
    }

    [Fact]
    public async Task Secretary_CanChangeEmailOfMemberWithoutRole()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await SeedPlainMemberAsync(factory);

        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var response = await MembersTestHelper.PostFormAsync(
            client, secretaryId, $"/Members/Edit/{memberId}",
            new Dictionary<string, string?>
            {
                ["Input.MemberNumber"] = "403",
                ["Input.FirstName"] = "Socia",
                ["Input.LastName"] = "Sense Carrec",
                ["Input.Email"] = "socia.nova@example.org",
                ["Input.Phone"] = "",
                ["Input.NationalId"] = "",
                ["Input.Alias"] = "",
                ["Input.CoHolderName"] = "",
                ["Input.JoinedOn"] = today.ToString("yyyy-MM-dd"),
                ["Input.SendInvitation"] = "false",
            });

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(
            "socia.nova@example.org", (await db.Members.FindAsync(memberId))!.Email);
    }

    [Fact]
    public async Task Admin_CanChangeEmailOfRoleHolder()
    {
        using var factory = CreateFactory();
        var client = NoRedirectClient(factory);
        var adminId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "admin@example.org", number: 404,
            firstName: "Ada", lastName: "Ministra", roles: AppRole.Admin);
        var treasurerId = await SeedTreasurerAsync(factory);

        var response = await MembersTestHelper.PostFormAsync(
            client, adminId, $"/Members/Edit/{treasurerId}",
            EditFields(factory, "tresorera.nova@example.org"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        Assert.Equal(
            "tresorera.nova@example.org", (await db.Members.FindAsync(treasurerId))!.Email);
    }

    [Fact]
    public async Task Service_RejectsEmailChangeOfRoleHolder_WithoutAdminFlag()
    {
        using var factory = CreateFactory();
        var treasurerId = await SeedTreasurerAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var values = new Member
            {
                MemberNumber = Number,
                FirstName = "Tresorer",
                LastName = "Amb Carrec",
                Email = "manipulada@example.org",
                JoinedOn = new DateOnly(2027, 1, 10),
            };

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.UpdateAsync(treasurerId, values));
            Assert.Contains(
                ex.Violations,
                v => v.Field == nameof(Member.Email)
                    && v.Code == MemberRuleCode.EmailRequiresAdmin);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(treasurerId))!;
            Assert.Equal("tresorera@example.org", member.Email);
            Assert.Equal("Tresorer", member.FirstName);
        }
    }

    [Fact]
    public async Task Service_AllowsEmailChangeOfRoleHolder_WithAdminFlag()
    {
        using var factory = CreateFactory();
        var treasurerId = await SeedTreasurerAsync(factory);

        using (var scope = factory.Services.CreateScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
            var values = new Member
            {
                MemberNumber = Number,
                FirstName = "Tresorer",
                LastName = "Amb Carrec",
                Email = "tresorera.nova@example.org",
                JoinedOn = new DateOnly(2027, 1, 10),
            };

            var changed = await registry.UpdateAsync(
                treasurerId, values, actorIsAdmin: true);
            Assert.Contains(nameof(Member.Email), changed);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(
                "tresorera.nova@example.org",
                (await db.Members.FindAsync(treasurerId))!.Email);
        }
    }
}
