namespace Asocia.Core.Settings;

// Socio que se quiere anonimizar desde Ajustes → Privacidad: lo justo para
// comprobar el número escrito como confirmación.
public sealed record PrivacyAnonymizationTarget(int MemberId, int? MemberNumber);

// Lecturas de Ajustes → Privacidad, implementadas con EF en Infrastructure.
// Calculan «hoy» en la zona horaria de la asociación.
public interface IPrivacySettingsQueryService
{
    // Ver IPrivacySettingsService.GetAsync.
    Task<PrivacySettingsPage> GetAsync(CancellationToken ct = default);

    // Ver IPrivacySettingsService.GetCandidateCountAsync.
    Task<int?> GetCandidateCountAsync(CancellationToken ct = default);

    // Exsocios que ya han superado el plazo de conservación vigente. Vacío
    // si el plazo está desactivado.
    Task<IReadOnlyList<PrivacyCandidate>> ListCandidatesAsync(CancellationToken ct = default);

    // El socio con ese id (sea o no exsocio), o null si no existe.
    Task<PrivacyAnonymizationTarget?> FindAnonymizationTargetAsync(
        int memberId, CancellationToken ct = default);
}
