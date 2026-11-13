using System.Net;
using System.Text;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

public sealed class MemberAliasTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static Task<int> SeedSecretaryAsync(AsociaWebFactory factory, int number = 1) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: $"secretaria{number}@example.org", firstName: "Secretaria",
            lastName: "Junta", number: number, roles: AppRole.Secretary);

    [Fact]
    public async Task CreateAsync_TrimsAlias_AndBlankBecomesNull()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var trimmed = await registry.CreateAsync(new Member
        {
            MemberNumber = 71,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi71@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = "  Parella Pere  ",
        });
        Assert.Equal("Parella Pere", trimmed.Alias);

        var blank = await registry.CreateAsync(new Member
        {
            MemberNumber = 72,
            FirstName = "Anna",
            LastName = "Roig Gil",
            Email = "anna72@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = "   ",
        });
        Assert.Null(blank.Alias);
    }

    [Fact]
    public async Task CreateAsync_AliasTooLong_ThrowsTooLong()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();

        var ex = await Assert.ThrowsAsync<MemberValidationException>(() => registry.CreateAsync(new Member
        {
            MemberNumber = 73,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi73@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = new string('a', 101),
        }));
        Assert.Contains(ex.Violations, v => v.Field == nameof(Member.Alias) && v.Code == MemberRuleCode.TooLong);
    }

    [Fact]
    public async Task UpdateAsync_AliasChange_RecordsHistory()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();

        var created = await registry.CreateAsync(new Member
        {
            MemberNumber = 74,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi74@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
        });
        var values = new Member
        {
            MemberNumber = 74,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi74@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = "Parella",
        };
        var changed = await registry.UpdateAsync(created.Id, values);
        Assert.Contains(nameof(Member.Alias), changed);
        var entry = await db.MemberHistoryEntries.SingleAsync(
            h => h.MemberId == created.Id && h.Kind == MemberHistoryKind.DataChanged);
        Assert.Contains("Alias", entry.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Parella", entry.Details ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_SearchFindsByAlias()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia1@example.org", number: 75,
            firstName: "Jordi", lastName: "Vila Roca");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.Alias = "Parella Pere";
            await db.SaveChangesAsync();
        }

        var byAlias = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=Parella");
        Assert.Contains("Vila Roca", byAlias, StringComparison.Ordinal);

        var missing = await MembersTestHelper.GetStringAsync(client, secretaryId, "/Members?Q=Inexistent");
        Assert.DoesNotContain("Vila Roca", missing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DetailsAndList_ShowAlias_Escaped()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia2@example.org", number: 76,
            firstName: "Jordi", lastName: "Vila Roca");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = (await db.Members.FindAsync(memberId))!;
            member.Alias = "<script>alert(1)</script>";
            await db.SaveChangesAsync();
        }

        // Ficha y listado muestran el alias con escapado HTML normal.
        var details = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Details/{memberId}");
        Assert.Contains("alert(1)", details, StringComparison.Ordinal);

        var rawList = await (await client.SendAsync(
            MembersTestHelper.Authed(HttpMethod.Get, "/Members?Q=Vila", secretaryId)))
            .Content.ReadAsStringAsync();
        Assert.Contains("&lt;script&gt;", rawList, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>alert(1)</script>", rawList, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_IncludesAlias_AndProtectsFormula()
    {
        var member = new Member
        {
            MemberNumber = 77,
            FirstName = "Jordi",
            LastName = "Vila Roca",
            Email = "jordi77@example.org",
            JoinedOn = new DateOnly(2027, 1, 10),
            Alias = "=SUMA(A1:A2)",
        };
        var text = Encoding.UTF8.GetString(MemberCsvExporter.Export([member]));
        Assert.Contains("Alias", text, StringComparison.Ordinal);
        Assert.Contains("'=SUMA(A1:A2)", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LeavePage_ShowsImmediateEffectNotice()
    {
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var secretaryId = await SeedSecretaryAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia3@example.org", number: 78,
            firstName: "Jordi", lastName: "Vila Roca");

        var html = await MembersTestHelper.GetStringAsync(client, secretaryId, $"/Members/Leave/{memberId}");
        Assert.Contains("efecto inmediato", html, StringComparison.OrdinalIgnoreCase);
    }
}
