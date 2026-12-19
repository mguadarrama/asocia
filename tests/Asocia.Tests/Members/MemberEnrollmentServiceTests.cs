using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Alta y edición completas (tarea 210): ficha, cuota mensual e invitación en
// una sola llamada. SQLite real y datos inventados.
public sealed class MemberEnrollmentServiceTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory()
    {
        var factory = new AsociaWebFactory(_data.Path);
        _ = factory.CreateClient();
        return factory;
    }

    private static WebApplicationFactory<Program> WithBaseUrl(AsociaWebFactory factory) =>
        factory.WithWebHostBuilder(
            builder => builder.UseSetting("Auth:PublicBaseUrl", "https://associacio.example"));

    private static Member NewMember(
        int number, string email, DateOnly joinedOn, int? feeTypeId = null,
        decimal? amount = null) =>
        new()
        {
            MemberNumber = number,
            FirstName = "Júlia",
            LastName = "Ferrer Casals",
            Email = email,
            JoinedOn = joinedOn,
            RecurringFeeTypeId = feeTypeId,
            RecurringFeeAmount = amount,
        };

    private static async Task<int> SeedMonthlyFeeTypeAsync(
        IServiceProvider services, string name = "Cuota mensual")
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var type = TestData.FeeType(
            name: name, kind: FeeKind.Periodic, period: FeePeriod.Monthly);
        db.FeeTypes.Add(type);
        await db.SaveChangesAsync();
        return type.Id;
    }

    [Fact]
    public async Task RegisterAsync_WithMonthlyFee_CreatesMemberAndCharges()
    {
        using var factory = CreateFactory();
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory.Services);
        var today = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);

        using var scope = factory.Services.CreateScope();
        var enrollment = scope.ServiceProvider.GetRequiredService<IMemberEnrollmentService>();

        var member = await enrollment.RegisterAsync(new MemberRegistrationCommand(
            NewMember(301, "alta@example.org", today, feeTypeId), SendInvitation: false));

        Assert.True(member.Id > 0);
        using var checkScope = factory.Services.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.Members.SingleAsync(m => m.Id == member.Id);
        Assert.Equal(feeTypeId, stored.RecurringFeeTypeId);
        Assert.True(await db.FeeCharges.AnyAsync(c => c.MemberId == member.Id));
        Assert.True(await db.MemberHistoryEntries.AnyAsync(
            h => h.MemberId == member.Id && h.Kind == MemberHistoryKind.Joined));
    }

    [Fact]
    public async Task RegisterAsync_WithInvitation_QueuesEmailAndMarksTheMember()
    {
        using var inner = CreateFactory();
        using var factory = WithBaseUrl(inner);
        var today = DateOnly.FromDateTime(inner.Time.GetUtcNow().UtcDateTime);

        using var scope = factory.Services.CreateScope();
        var enrollment = scope.ServiceProvider.GetRequiredService<IMemberEnrollmentService>();

        var member = await enrollment.RegisterAsync(new MemberRegistrationCommand(
            NewMember(305, "invitada@example.org", today), SendInvitation: true));

        using var checkScope = factory.Services.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.Members.SingleAsync(m => m.Id == member.Id);
        Assert.NotNull(stored.InvitedAtUtc);
        Assert.True(await db.OutboxMessages.AnyAsync(o =>
            o.ToAddress == "invitada@example.org"
            && o.Category == MemberEmailCategories.Invitation));
    }

    [Fact]
    public async Task UpdateRegistrationAsync_NewEmailAndFee_SavesGeneratesAndInvites()
    {
        using var inner = CreateFactory();
        using var factory = WithBaseUrl(inner);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "abans@example.org", number: 311);
        var feeTypeId = await SeedMonthlyFeeTypeAsync(factory.Services);
        var today = DateOnly.FromDateTime(inner.Time.GetUtcNow().UtcDateTime);

        using (var scope = factory.Services.CreateScope())
        {
            var enrollment = scope.ServiceProvider.GetRequiredService<IMemberEnrollmentService>();
            await enrollment.UpdateRegistrationAsync(new MemberUpdateCommand(
                memberId,
                NewMember(311, "despres@example.org", today, feeTypeId),
                SendInvitation: true,
                ActorIsBoard: true));
        }

        using var checkScope = factory.Services.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var stored = await db.Members.SingleAsync(m => m.Id == memberId);
        Assert.Equal("despres@example.org", stored.Email);
        Assert.Equal(feeTypeId, stored.RecurringFeeTypeId);
        Assert.NotNull(stored.InvitedAtUtc);
        Assert.True(await db.FeeCharges.AnyAsync(c => c.MemberId == memberId));
        Assert.True(await db.OutboxMessages.AnyAsync(o =>
            o.ToAddress == "despres@example.org"
            && o.Category == MemberEmailCategories.Invitation));
    }
}
