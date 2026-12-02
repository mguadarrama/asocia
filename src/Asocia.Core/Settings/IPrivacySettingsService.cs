namespace Asocia.Core.Settings;

// Motivos por los que no se puede guardar el aviso o anonimizar desde
// Ajustes → Privacidad. Los errores de la anonimización en sí (plazo,
// ficha que no es exsocio…) siguen saliendo como MemberAnonymizationException.
public enum PrivacySettingsErrorCode
{
    MemberNotFound,
    ConfirmationMismatch,
    NoticeTooLong,
}

public sealed class PrivacySettingsException(
    PrivacySettingsErrorCode code, string? expected = null)
    : InvalidOperationException($"No se puede completar la acción de privacidad: {code}.")
{
    public PrivacySettingsErrorCode Code { get; } = code;

    // Lo que había que escribir para confirmar, para que la página componga
    // el mismo mensaje traducido que antes. Solo con ConfirmationMismatch.
    public string? Expected { get; } = expected;
}

public static class PrivacyRules
{
    // Longitud máxima del aviso propio de la asociación.
    public const int NoticeMaxLength = 20000;
}

// Un exsocio que ya ha superado el plazo de conservación, tal como sale en
// la lista: sin entidad de EF.
public sealed record PrivacyCandidate(
    int MemberId,
    int? MemberNumber,
    string FullName,
    DateOnly? LeftOn,
    bool HasPendingCharges);

// Todo lo que necesita la pantalla: el plazo, el aviso guardado y los
// candidatos del plazo vigente.
public sealed record PrivacySettingsPage(
    int? AnonymizeAfterYears,
    string? PrivacyNotice,
    IReadOnlyList<PrivacyCandidate> Candidates)
{
    public bool RetentionConfigured => AnonymizeAfterYears is > 0;
}

// Texto del aviso. Vacío o en blanco borra el propio y vuelve al texto por
// defecto de los recursos.
public sealed record PrivacyNoticeCommand(string? PrivacyNotice);

// Anonimización de un exsocio. Confirmation es el número de socio escrito
// para confirmar; el servicio lo revalida porque el POST se puede manipular.
public sealed record PrivacyAnonymizeCommand(
    int MemberId,
    int AdminMemberId,
    string? Confirmation);

// Anonimización de todos los candidatos. Confirmation es el número de
// candidatos que escribe el administrador.
public sealed record PrivacyAnonymizeAllCommand(
    int AdminMemberId,
    string? Confirmation);

// Lecturas y acciones de Ajustes → Privacidad. La anonimización se delega
// en IMemberAnonymizer, que sigue siendo el único que borra datos.
public interface IPrivacySettingsService
{
    // Plazo configurado, aviso guardado y candidatos del plazo, con los
    // que tienen cuotas pendientes marcados.
    Task<PrivacySettingsPage> GetAsync(CancellationToken ct = default);

    // Número de candidatos para la entrada «Privacidad» del menú: null
    // cuando el plazo está desactivado, igual que antes.
    Task<int?> GetCandidateCountAsync(CancellationToken ct = default);

    // Guarda el aviso propio (recortado). Si pasa del máximo lanza
    // PrivacySettingsException con NoticeTooLong.
    Task SaveNoticeAsync(PrivacyNoticeCommand command, CancellationToken ct = default);

    // Comprueba el número escrito y anonimiza a un exsocio. Devuelve 1.
    // Lanza MemberNotFound o ConfirmationMismatch si no se puede, y
    // MemberAnonymizationException si el anonymizer la rechaza.
    Task<int> AnonymizeAsync(PrivacyAnonymizeCommand command, CancellationToken ct = default);

    // Comprueba el número de candidatos y los anonimiza todos en una sola
    // transacción. Sin candidatos devuelve 0 y no exige confirmación.
    Task<int> AnonymizeAllAsync(PrivacyAnonymizeAllCommand command, CancellationToken ct = default);
}
