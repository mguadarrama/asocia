using Asocia.Core.Members;

namespace Asocia.Core.Auth;

public enum MagicLinkRequestOutcome
{
    Sent,
    Unknown,
    RateLimited,
}

// Resultado de pedir un enlace: si Outcome es Sent, Token trae el token en
// claro (para componer el email) y Member el socio. En otro caso no se ha
// generado nada y la pagina muestra el mismo mensaje generico.
public sealed record MagicLinkRequestResult(MagicLinkRequestOutcome Outcome, Member? Member, string? Token);

public enum MagicLinkFailure
{
    NotFound,
    Used,
    Expired,
    Inactive,
}

// Resultado de validar o consumir un enlace.
public sealed record MagicLinkValidationResult(bool IsValid, Member? Member, MagicLinkFailure? Failure);

// Logica de los tokens: emitir, validar y consumir. La emision la
// procesa en serie el consumidor de LoginRequestQueue, en su propio
// scope; el envio del email lo hace el consumidor con los textos
// localizados.
public interface IMagicLinkService
{
    // Emite un enlace para el email ya normalizado: busca al socio activo,
    // aplica el limite por email, genera el token y guarda su hash. Si
    // Outcome es Sent, Token trae el token en claro y Member el socio.
    Task<MagicLinkRequestResult> IssueAsync(string normalizedEmail, CancellationToken ct = default);

    Task<MagicLinkValidationResult> ValidateAsync(string token, CancellationToken ct = default);

    Task<MagicLinkValidationResult> ConsumeAsync(string token, CancellationToken ct = default);

    // Borra los tokens caducados hace mas de 7 dias. Devuelve cuantos borra.
    Task<int> PurgeExpiredAsync(CancellationToken ct = default);
}
