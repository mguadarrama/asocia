using System.Net;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Api;
using Asocia.Tests.Api.Members;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 247: al cambiar el email de una persona con cargo se avisa al email
// antiguo. El aviso se encola (outbox) y no se manda a los socios sin cargo.
public sealed class MemberEmailChangeNoticeTests
{
    private static object MemberBody(string email, int memberNumber) => new
    {
        memberNumber,
        firstName = "Núria",
        lastName = "Pou Estel",
        email,
        phone = (string?)null,
        nationalId = (string?)null,
        alias = (string?)null,
        coHolderName = (string?)null,
        joinedOn = "2027-01-15",
        recurringFeeTypeId = (int?)null,
        recurringFeeAmount = (decimal?)null,
        sendInvitation = false,
    };

    [Fact]
    public async Task ChangeEmail_OfRoleHolder_EnqueuesNoticeToOldEmail()
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var target = await MembersApi.AddMemberAsync(fixture, AppRole.President);
        var oldEmail = target.Email!;
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{target.Id}/email",
            new { email = MembersApi.Email("nuevo-cargo") },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var notice = await db.OutboxMessages.SingleAsync();
        Assert.Equal(oldEmail, notice.ToAddress);
        Assert.Equal(MemberEmailCategories.EmailChange, notice.Category);
        Assert.Contains("email", notice.Subject, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FullEdit_OfRoleHolder_AlsoEnqueuesNoticeToOldEmail()
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var target = await MembersApi.AddMemberAsync(fixture, AppRole.Treasurer);
        var oldEmail = target.Email!;
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{target.Id}",
            MemberBody(MembersApi.Email("cargo-editado"), target.MemberNumber!.Value),
            csrf);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var notice = await db.OutboxMessages.SingleAsync();
        Assert.Equal(oldEmail, notice.ToAddress);
        Assert.Equal(MemberEmailCategories.EmailChange, notice.Category);
    }

    [Fact]
    public async Task ChangeEmail_OfMemberWithoutRole_DoesNotEnqueueNotice()
    {
        using var fixture = new ApiFixture();
        var actor = await MembersApi.AddMemberAsync(fixture, AppRole.Secretary);
        var target = await MembersApi.AddMemberAsync(fixture);
        var (client, csrf) = await MembersApi.SignedInAsync(fixture, actor.Id);
        using var _ = client;

        var response = await MembersApi.PutJsonAsync(
            client,
            $"/api/v1/members/{target.Id}/email",
            new { email = MembersApi.Email("socia-nueva") },
            csrf);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await MembersApi.CountOutboxAsync(fixture));
    }
}
