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
    public async Task Service_RejectsEmailChangeOfRoleHolder_WithoutBoardFlag()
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
                    && v.Code == MemberRuleCode.EmailRequiresBoard);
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
    public async Task Service_AllowsEmailChangeOfRoleHolder_WithBoardFlag()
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
                treasurerId, values, actorIsBoard: true);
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
