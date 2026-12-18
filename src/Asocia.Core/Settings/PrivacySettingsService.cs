using System.Globalization;
using Asocia.Core.Common;
using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Caso de uso de Ajustes → Privacidad: aviso propio y anonimización con
// confirmación escrita. Las lecturas (plazo, aviso y candidatos) van por
// IPrivacySettingsQueryService, y la anonimización en sí la hace
// IMemberAnonymizer, que sigue siendo el único que borra datos.
public sealed class PrivacySettingsService(
    IPrivacySettingsQueryService queries,
    IAssociationSettingsRepository settingsRepository,
    IUnitOfWork unitOfWork,
    IAssociationSettingsProvider provider,
    IMemberAnonymizer anonymizer,
    TimeProvider timeProvider) : IPrivacySettingsService
{
    public Task<PrivacySettingsPage> GetAsync(CancellationToken ct = default) =>
        queries.GetAsync(ct);

    public Task<int?> GetCandidateCountAsync(CancellationToken ct = default) =>
        queries.GetCandidateCountAsync(ct);

    public async Task SaveNoticeAsync(
        PrivacyNoticeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var notice = string.IsNullOrWhiteSpace(command.PrivacyNotice)
            ? null
            : command.PrivacyNotice.Trim();
        if (notice is { Length: > PrivacyRules.NoticeMaxLength })
        {
            throw new PrivacySettingsException(PrivacySettingsErrorCode.NoticeTooLong);
        }

        var settings = await settingsRepository.FindAsync(ct);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1 };
            settingsRepository.Add(settings);
        }

        settings.PrivacyNotice = notice;
        settings.UpdatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await unitOfWork.SaveChangesAsync(ct);
        provider.Invalidate();
    }

    public async Task<int> AnonymizeAsync(
        PrivacyAnonymizeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var member = await queries.FindAnonymizationTargetAsync(command.MemberId, ct)
            ?? throw new PrivacySettingsException(PrivacySettingsErrorCode.MemberNotFound);

        var expected = member.MemberNumber?.ToString(CultureInfo.InvariantCulture) ?? "";
        if (!string.Equals(
            (command.Confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            throw new PrivacySettingsException(
                PrivacySettingsErrorCode.ConfirmationMismatch, expected);
        }

        // Esta pantalla solo anonimiza exsocios que ya han superado el plazo
        // de conservación: nunca se adelanta la anonimización.
        await anonymizer.AnonymizeAsync(
            command.MemberId, command.AdminMemberId, atMemberRequest: false, ct);
        return 1;
    }

    public async Task<int> AnonymizeAllAsync(
        PrivacyAnonymizeAllCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var candidates = await queries.ListCandidatesAsync(ct);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var expected = candidates.Count.ToString(CultureInfo.InvariantCulture);
        if (!string.Equals(
            (command.Confirmation ?? "").Trim(), expected, StringComparison.Ordinal))
        {
            throw new PrivacySettingsException(
                PrivacySettingsErrorCode.ConfirmationMismatch, expected);
        }

        return await anonymizer.AnonymizeManyAsync(
            candidates.Select(c => c.MemberId).ToList(), command.AdminMemberId, ct);
    }
}
