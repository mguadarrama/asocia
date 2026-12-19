using System.Net;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 060: sin la marca de petición del exsocio (derecho de supresión), la
// anonimización solo se permite cuando ya ha pasado el plazo de conservación
// configurado, con la misma regla que PrivacyCandidates. Datos inventados.
public sealed class MemberAnonymizationRetentionTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private sealed record Seed(int MemberId, int AdminId);

    // Exsocio dado de baja hace diez días, con un plazo de conservación de
    // cinco años de fondo.
    private static async Task<Seed> SeedAsync(AsociaWebFactory factory, int? retentionYears = 5)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        var admin = TestData.Member(email: "admin.retention@example.org", firstName: "Ada", lastName: "Ministra");
        admin.MemberNumber = 700;
        var member = TestData.Member(
            email: "baixa.retention@example.org", firstName: "Jordi", lastName: "Vila Roca",
            joinedOn: today.AddYears(-10));
        member.MemberNumber = 701;
        member.LeftOn = today.AddDays(-10);
        member.LeaveReason = LeaveReason.Voluntary;
        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
        await db.SaveChangesAsync();

        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = retentionYears;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();

        return new Seed(member.Id, admin.Id);
    }

    // La regla del servicio y la lista de candidatos de Privacidad no pueden
    // separarse: si una cambia, este test lo dice.
    [Fact]
    public async Task RetentionRule_MatchesPrivacySettingsService()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory, retentionYears: 2);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
        var cutoff = MemberRetention.Cutoff(today, 2);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var exactlyOnCutoff = TestData.Member(email: "cutoff@example.org", firstName: "Just", lastName: "Avui");
            exactlyOnCutoff.LeftOn = cutoff;
            exactlyOnCutoff.LeaveReason = LeaveReason.Voluntary;
            var beforeCutoff = TestData.Member(email: "abans@example.org", firstName: "Abans", lastName: "Ahir");
            beforeCutoff.LeftOn = cutoff.AddDays(-1);
            beforeCutoff.LeaveReason = LeaveReason.Voluntary;
            db.Members.AddRange(exactlyOnCutoff, beforeCutoff);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var privacy = scope.ServiceProvider.GetRequiredService<IPrivacySettingsService>();
            var page = await privacy.GetAsync();
            var expected = await db.Members
                .Where(m => m.Id == seed.MemberId || m.Email == "cutoff@example.org" || m.Email == "abans@example.org")
                .ToListAsync();
            var expectedIds = expected
                .Where(m => MemberRetention.HasElapsed(m.LeftOn, today, 2))
                .Select(m => m.Id)
                .OrderBy(id => id);
            Assert.Equal(expectedIds, page.Candidates.Select(c => c.MemberId).OrderBy(id => id));
            Assert.Single(page.Candidates, c => c.MemberId == expected.Single(m => m.Email == "abans@example.org").Id);
            Assert.DoesNotContain(page.Candidates, c => c.MemberId == expected.Single(m => m.Email == "cutoff@example.org").Id);
        }
    }
}
