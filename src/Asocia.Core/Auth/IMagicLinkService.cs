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

// Logica de los tokens: generar, guardar el hash, validar y consumir.
// El envio del email lo hace la pagina, que tiene los textos localizados.
public interface IMagicLinkService
{
    Task<MagicLinkRequestResult> RequestAsync(string email, CancellationToken ct = default);

    Task<MagicLinkValidationResult> ValidateAsync(string token, CancellationToken ct = default);

    Task<MagicLinkValidationResult> ConsumeAsync(string token, CancellationToken ct = default);

    // Borra los tokens caducados hace mas de 7 dias. Devuelve cuantos borra.
    Task<int> PurgeExpiredAsync(CancellationToken ct = default);
}
