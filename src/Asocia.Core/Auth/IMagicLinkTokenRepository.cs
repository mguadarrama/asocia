namespace Asocia.Core.Auth;

// Puerto de salida de los enlaces mágicos. Lo implementa
// EfMagicLinkTokenRepository sobre el AsociaDbContext del scope: lo que se
// añade se guarda con IUnitOfWork. Solo maneja hashes, nunca el token en
// claro.
public interface IMagicLinkTokenRepository
{
    // Enlaces emitidos para el socio desde ese instante (límite por email).
    Task<int> CountIssuedSinceAsync(int memberId, DateTime sinceUtc, CancellationToken ct = default);

    // El enlace con ese hash, con su socio cargado y con seguimiento, o null.
    Task<MagicLinkToken?> FindByHashWithMemberAsync(string tokenHash, CancellationToken ct = default);

    // Marca el enlace como usado solo si sigue libre (UsedAtUtc a null). Se
    // ejecuta en el momento y de forma atómica: de dos peticiones a la vez,
    // solo una recibe true.
    Task<bool> TryMarkUsedAsync(int tokenId, DateTime usedAtUtc, CancellationToken ct = default);

    // Borra en el momento los enlaces caducados antes de ese instante.
    // Devuelve cuántos borra.
    Task<int> DeleteExpiredBeforeAsync(DateTime limitUtc, CancellationToken ct = default);

    void Add(MagicLinkToken token);
}
