using System.Globalization;
using Asocia.Core.Members;
using Asocia.Tests.Support;
using Asocia.Web.Pages.Members;
using Asocia.Web.Resources.Members;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Asocia.Tests.Members;

// MemberViolationText.MaxLength tiene en cuenta Notes (2000), Alias (100)
// y CoHolderName (200): el mensaje muestra el límite correcto.
public sealed class MemberViolationTextTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Theory]
    [InlineData(nameof(Member.Notes), 2000)]
    [InlineData(nameof(Member.Alias), 100)]
    [InlineData(nameof(Member.CoHolderName), 200)]
    public void ForForm_TooLong_ShowsCorrectLimit(string field, int maxLength)
    {
        var text = Localizer();

        var message = MemberViolationText.ForForm(new MemberRuleViolation(field, MemberRuleCode.TooLong), text);

        Assert.Contains(maxLength.ToString(CultureInfo.InvariantCulture), message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(nameof(Member.Notes), 2000)]
    [InlineData(nameof(Member.Alias), 100)]
    [InlineData(nameof(Member.CoHolderName), 200)]
    public void ForImportRow_TooLong_ShowsCorrectLimit(string field, int maxLength)
    {
        var text = Localizer();

        var message = MemberViolationText.ForImportRow(new MemberRuleViolation(field, MemberRuleCode.TooLong), text);

        Assert.Contains(maxLength.ToString(CultureInfo.InvariantCulture), message, StringComparison.Ordinal);
    }

    private IStringLocalizer<MembersText> Localizer()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IStringLocalizer<MembersText>>();
    }
}
