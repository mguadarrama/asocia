using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Reglas del registro probadas sin interfaz, contra IMemberRegistryService.
public sealed class MemberRegistryServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory Boot(out IServiceScope scope, out IMemberRegistryService registry)
    {
        var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();
        scope = factory.Services.CreateScope();
        registry = scope.ServiceProvider.GetRequiredService<IMemberRegistryService>();
        return factory;
    }

    private static Member NewMember(
        int number = 7, string email = "socia7@example.org", DateOnly? joinedOn = null) =>
        new()
        {
            MemberNumber = number,
            FirstName = "Júlia",
            LastName = "Ferrer Casals",
            Email = email,
            JoinedOn = joinedOn ?? new DateOnly(2027, 1, 10),
        };

    [Fact]
    public async Task CreateAsync_Valid_PersistsMemberWithJoinedHistory()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var member = await registry.CreateAsync(NewMember());

            Assert.True(member.Id > 0);
            Assert.False(string.IsNullOrEmpty(member.SecurityStamp));

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.True(await db.MemberHistoryEntries.AnyAsync(
                h => h.MemberId == member.Id && h.Kind == MemberHistoryKind.Joined));
        }
    }

    [Fact]
    public async Task CreateAsync_DuplicateEmail_ThrowsWithEmailTaken()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            await registry.CreateAsync(NewMember());

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.CreateAsync(NewMember(number: 8, email: "  SOCIA7@Example.org ")));

            Assert.Contains(
                ex.Violations,
                v => v.Field == nameof(Member.Email) && v.Code == MemberRuleCode.EmailTaken);
        }
    }

    [Fact]
    public async Task CreateAsync_DuplicateNumber_ThrowsWithNumberTaken()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            await registry.CreateAsync(NewMember());

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.CreateAsync(NewMember(email: "otra@example.org")));

            Assert.Contains(
                ex.Violations,
                v => v.Field == nameof(Member.MemberNumber) && v.Code == MemberRuleCode.NumberTaken);
        }
    }

    [Fact]
    public async Task CreateAsync_FutureJoinedOn_ThrowsWithJoinedInFuture()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.CreateAsync(NewMember(joinedOn: today.AddDays(1))));

            Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.JoinedInFuture);
        }
    }

    [Fact]
    public async Task UpdateAsync_ChangesFields_ReturnsNamesAndRecordsHistoryWithoutValues()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var created = await registry.CreateAsync(NewMember());
            var values = NewMember();
            values.FirstName = "Jordina";
            values.Email = "nueva@example.org";

            var changed = await registry.UpdateAsync(created.Id, values);

            Assert.Contains(nameof(Member.FirstName), changed);
            Assert.Contains(nameof(Member.Email), changed);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var entry = await db.MemberHistoryEntries.SingleAsync(
                h => h.MemberId == created.Id && h.Kind == MemberHistoryKind.DataChanged);
            Assert.Contains("FirstName", entry.Details, StringComparison.Ordinal);
            Assert.DoesNotContain("Jordina", entry.Details ?? "", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task UpdateAsync_EmailChange_RotatesStamp_AndRevokesPendingTokens()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var created = await registry.CreateAsync(NewMember());
            var oldStamp = created.SecurityStamp;
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var now = factory.Time.GetUtcNow().UtcDateTime;
            db.MagicLinkTokens.Add(
                new Asocia.Core.Auth.MagicLinkToken
                {
                    MemberId = created.Id,
                    TokenHash = Asocia.Core.Auth.MagicLinkTokens.Hash("token-pendiente"),
                    CreatedAtUtc = now,
                    ExpiresAtUtc = now.AddMinutes(15),
                });
            await db.SaveChangesAsync();

            var values = NewMember();
            values.Email = "nova@example.org";
            var changed = await registry.UpdateAsync(created.Id, values);

            Assert.Contains(nameof(Member.Email), changed);
            var fresh = await db.Members.FindAsync(created.Id);
            Assert.NotEqual(oldStamp, fresh!.SecurityStamp);

            // Con un scope fresco: la revocacion queda guardada aunque la
            // entidad seguida en el scope anterior este obsoleta.
            using var freshScope = factory.Services.CreateScope();
            var freshDb = freshScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var token = await freshDb.MagicLinkTokens.SingleAsync();
            Assert.NotNull(token.UsedAtUtc);

            var magic = scope.ServiceProvider.GetRequiredService<Asocia.Core.Auth.IMagicLinkService>();
            var result = await magic.ConsumeAsync("token-pendiente");
            Assert.False(result.IsValid);
            Assert.Equal(Asocia.Core.Auth.MagicLinkFailure.Used, result.Failure);
        }
    }

    [Fact]
    public async Task UpdateAsync_DuplicateEmail_ThrowsWithEmailTaken()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            await registry.CreateAsync(NewMember(number: 7, email: "socia7@example.org"));
            var other = await registry.CreateAsync(NewMember(number: 8, email: "otra@example.org"));

            var values = NewMember(number: 8, email: "SOCIA7@example.org");
            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.UpdateAsync(other.Id, values));

            Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.EmailTaken);
        }
    }

    [Fact]
    public async Task LeaveAsync_SetsLeftOn_ChangesStamp_AndAddsHistory()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var created = await registry.CreateAsync(NewMember());
            var stampBefore = created.SecurityStamp;
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            await registry.LeaveAsync(created.Id, today, LeaveReason.UnpaidFees);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.ChangeTracker.Clear();
            var member = (await db.Members.FindAsync(created.Id))!;
            Assert.Equal(today, member.LeftOn);
            Assert.Equal(LeaveReason.UnpaidFees, member.LeaveReason);
            Assert.NotEqual(stampBefore, member.SecurityStamp);
            Assert.True(await db.MemberHistoryEntries.AnyAsync(
                h => h.MemberId == created.Id && h.Kind == MemberHistoryKind.Left));
        }
    }

    [Fact]
    public async Task LeaveAsync_Twice_ThrowsAlreadyLeft()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var created = await registry.CreateAsync(NewMember());
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
            await registry.LeaveAsync(created.Id, today, LeaveReason.Voluntary);

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.LeaveAsync(created.Id, today, LeaveReason.Voluntary));

            Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.AlreadyLeft);
        }
    }

    [Fact]
    public async Task LeaveAsync_LastActiveAdmin_ReturnsError_AndKeepsMemberActive()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var admin = await registry.CreateAsync(NewMember(number: 40, email: "admin@example.org"));
            db.MemberRoles.Add(new MemberRole { MemberId = admin.Id, Role = AppRole.Admin });
            await db.SaveChangesAsync();
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            var error = await registry.LeaveAsync(admin.Id, today, LeaveReason.Voluntary);

            Assert.Equal(MemberRuleCode.LastActiveAdmin, error);
            db.ChangeTracker.Clear();
            Assert.Null((await db.Members.FindAsync(admin.Id))!.LeftOn);
            Assert.Equal(
                0,
                await db.MemberHistoryEntries.CountAsync(h => h.MemberId == admin.Id && h.Kind == MemberHistoryKind.Left));
        }
    }

    [Fact]
    public async Task LeaveAsync_WithAnotherActiveAdmin_Succeeds()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var first = await registry.CreateAsync(NewMember(number: 41, email: "admin1@example.org"));
            var second = await registry.CreateAsync(NewMember(number: 42, email: "admin2@example.org"));
            db.MemberRoles.Add(new MemberRole { MemberId = first.Id, Role = AppRole.Admin });
            db.MemberRoles.Add(new MemberRole { MemberId = second.Id, Role = AppRole.Admin });
            await db.SaveChangesAsync();
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            var error = await registry.LeaveAsync(first.Id, today, LeaveReason.Voluntary);

            Assert.Null(error);
            db.ChangeTracker.Clear();
            Assert.Equal(today, (await db.Members.FindAsync(first.Id))!.LeftOn);
        }
    }

    [Fact]
    public async Task LeaveAsync_InactiveAdmin_DoesNotCount_AsActiveAdmin_InEitherPath()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var first = await registry.CreateAsync(NewMember(number: 41, email: "admin1@example.org"));
            var second = await registry.CreateAsync(NewMember(number: 42, email: "admin2@example.org"));
            db.MemberRoles.Add(new MemberRole { MemberId = first.Id, Role = AppRole.Admin });
            db.MemberRoles.Add(new MemberRole { MemberId = second.Id, Role = AppRole.Admin });
            await db.SaveChangesAsync();
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            // El primero se da de baja: queda como Admin inactivo.
            Assert.Null(await registry.LeaveAsync(first.Id, today, LeaveReason.Voluntary));

            // Ninguno de los dos caminos lo cuenta como activo: el
            // segundo es ahora el ultimo administrador activo.
            var roles = scope.ServiceProvider.GetRequiredService<IRoleAssignmentService>();
            Assert.True(await roles.IsLastActiveAdminAsync(second.Id));
            Assert.Equal(MemberRuleCode.LastActiveAdmin, await registry.LeaveAsync(second.Id, today, LeaveReason.Voluntary));
        }
    }

    [Fact]
    public async Task RejoinAsync_KeepsNumber_AndAddsHistory()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var created = await registry.CreateAsync(NewMember(number: 32));
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
            await registry.LeaveAsync(created.Id, today.AddDays(-10), LeaveReason.Voluntary);

            await registry.RejoinAsync(created.Id, today);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.ChangeTracker.Clear();
            var member = (await db.Members.FindAsync(created.Id))!;
            Assert.Null(member.LeftOn);
            Assert.Equal(32, member.MemberNumber);
            Assert.True(await db.MemberHistoryEntries.AnyAsync(
                h => h.MemberId == created.Id && h.Kind == MemberHistoryKind.Rejoined));
        }
    }

    [Fact]
    public async Task LeaveAsync_RemovesRoles_AndRejoinDoesNotRestoreThem()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var created = await registry.CreateAsync(NewMember(number: 33));
            db.MemberRoles.Add(new MemberRole { MemberId = created.Id, Role = AppRole.Treasurer });
            await db.SaveChangesAsync();
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            Assert.Null(await registry.LeaveAsync(created.Id, today.AddDays(-10), LeaveReason.Voluntary));
            db.ChangeTracker.Clear();
            Assert.False(await db.MemberRoles.AnyAsync(r => r.MemberId == created.Id));
            Assert.True(await db.MemberHistoryEntries.AnyAsync(
                h => h.MemberId == created.Id && h.Kind == MemberHistoryKind.RolesChanged));

            await registry.RejoinAsync(created.Id, today);
            db.ChangeTracker.Clear();
            Assert.False(await db.MemberRoles.AnyAsync(r => r.MemberId == created.Id));
        }
    }

    // "Hoy" es el día de la asociación (Europe/Madrid por defecto), no el de
    // UTC: a las 22:30 UTC del 30 de junio en Madrid ya es 1 de julio.
    [Fact]
    public async Task CreateAsync_JoinedOnLocalToday_IsAccepted_WhenUtcIsStillYesterday()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            factory.Time.SetUtcNow(new DateTimeOffset(2027, 6, 30, 22, 30, 0, TimeSpan.Zero));

            var member = await registry.CreateAsync(NewMember(joinedOn: new DateOnly(2027, 7, 1)));

            Assert.True(member.Id > 0);
        }
    }

    [Fact]
    public async Task RejoinAsync_WhenActive_ThrowsAlreadyActive()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var created = await registry.CreateAsync(NewMember());
            var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

            var ex = await Assert.ThrowsAsync<MemberValidationException>(
                () => registry.RejoinAsync(created.Id, today));

            Assert.Contains(ex.Violations, v => v.Code == MemberRuleCode.AlreadyActive);
        }
    }

    [Fact]
    public async Task PreviewImportAsync_MixedFile_ReturnsFiveValidWithCodes()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var content = File.ReadAllText(MembersTestHelper.FixturePath("import-mixto.csv"));

            var preview = await registry.PreviewImportAsync(content);

            Assert.Equal(5, preview.ValidRows.Count);
            Assert.Equal(2, preview.ErrorRows.Count);
            Assert.All(preview.ErrorRows, e => Assert.NotEmpty(e.Violations));
            Assert.Contains(
                preview.ErrorRows.SelectMany(e => e.Violations),
                v => v.Code == MemberRuleCode.DuplicateInFile);
        }
    }

    [Fact]
    public async Task PreviewImportAsync_DatabaseDuplicates_ReturnsTakenCodes()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            await registry.CreateAsync(NewMember(number: 101, email: "socia101@example.org"));
            var content = File.ReadAllText(MembersTestHelper.FixturePath("import-mixto.csv"));

            var preview = await registry.PreviewImportAsync(content);
            var codes = preview.ErrorRows.SelectMany(e => e.Violations).Select(v => v.Code);

            Assert.Contains(MemberRuleCode.NumberTaken, codes);
            Assert.Contains(MemberRuleCode.EmailTaken, codes);
        }
    }

    [Fact]
    public async Task CommitImportAsync_InsertsAllValid_WithJoinedHistory()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var content = File.ReadAllText(MembersTestHelper.FixturePath("import-mixto.csv"));
            var preview = await registry.PreviewImportAsync(content);

            var imported = await registry.CommitImportAsync(preview);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(5, imported);
            Assert.Equal(5, await db.Members.CountAsync());
            Assert.Equal(5, await db.MemberHistoryEntries.CountAsync(h => h.Kind == MemberHistoryKind.Joined));
        }
    }

    [Fact]
    public async Task CommitImportAsync_WithConflict_ThrowsAndInsertsNothing()
    {
        using var factory = Boot(out var scope, out var registry);
        using (scope)
        {
            var content = File.ReadAllText(MembersTestHelper.FixturePath("import-mixto.csv"));
            var preview = await registry.PreviewImportAsync(content);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            db.Members.Add(NewMember(number: preview.ValidRows[0].MemberNumber, email: "conflicto@example.org"));
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<MemberValidationException>(() => registry.CommitImportAsync(preview));

            db.ChangeTracker.Clear();
            Assert.Equal(1, await db.Members.CountAsync());
            Assert.Equal(0, await db.MemberHistoryEntries.CountAsync());
        }
    }
}
