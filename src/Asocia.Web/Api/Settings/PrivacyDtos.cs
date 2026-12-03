using Asocia.Core.Settings;

namespace Asocia.Web.Api.Settings;

// Ajustes → Privacidad tal como los pinta la pagina: plazo de
// conservacion, aviso propio y exsocios que ya lo han superado.
public sealed record PrivacyResponse(
    int? AnonymizeAfterYears,
    bool RetentionConfigured,
    string? PrivacyNotice,
    IReadOnlyList<PrivacyCandidateResponse> Candidates);

public sealed record PrivacyCandidateResponse(
    int MemberId,
    int? MemberNumber,
    string FullName,
    DateOnly? LeftOn,
    bool HasPendingCharges);

// Texto del aviso. Vacio o en blanco vuelve al texto por defecto.
public sealed record PrivacyNoticeRequest(string? PrivacyNotice);

// Aviso de privacidad publico: el texto de la asociacion o el de por
// defecto (en el idioma de la peticion) troceado en parrafos. No lleva
// ningun dato interno ni de otros socios.
public sealed record PublicPrivacyNoticeResponse(
    string AssociationName,
    string? ContactEmail,
    IReadOnlyList<string> Paragraphs);

// Numero de socio (o cantidad de candidatos) escrito para confirmar.
public sealed record PrivacyConfirmRequest(string? Confirmation);

public sealed record PrivacyAnonymizedResponse(int Anonymized);

// Contador de la entrada «Privacidad» del menú: null cuando el plazo está
// desactivado.
public sealed record PrivacyCandidateCountResponse(int? Count);

internal static class PrivacyMapper
{
    public static PrivacyResponse ToResponse(PrivacySettingsPage page) =>
        new(
            page.AnonymizeAfterYears,
            page.RetentionConfigured,
            page.PrivacyNotice,
            page.Candidates
                .Select(candidate => new PrivacyCandidateResponse(
                    candidate.MemberId,
                    candidate.MemberNumber,
                    candidate.FullName,
                    candidate.LeftOn,
                    candidate.HasPendingCharges))
                .ToList());
}
