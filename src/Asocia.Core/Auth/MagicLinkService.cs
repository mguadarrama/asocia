using System.Security.Cryptography;
using System.Text;
using Asocia.Core.Common;
using Asocia.Core.Members;

namespace Asocia.Core.Auth;

// Tokens de enlace mágico: generar, guardar el hash, validar y consumir.
// Nunca se guarda ni se devuelve el token en claro, salvo al generarlo
// para que quien llama componga el email. El token nunca se escribe en el
// log. La emisión la procesa en serie LoginRequestConsumer, así que el
// recuento por email queda serializado.
public sealed class MagicLinkService(
    IMemberRepository members,
    IMagicLinkTokenRepository tokens,
    IUnitOfWork unitOfWork,
    AuthOptions options,
    TimeProvider time) : IMagicLinkService
{
    // Máximo de enlaces por email en cada ventana de 15 minutos.
    public const int MaxLinksPerEmail = 3;

    public static readonly TimeSpan EmailWindow = TimeSpan.FromMinutes(15);

    // Los tokens caducados hace más de 7 días se borran.
    public static readonly TimeSpan PurgeAfter = TimeSpan.FromDays(7);

    public async Task<MagicLinkRequestResult> IssueAsync(string normalizedEmail, CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var normalized = (normalizedEmail ?? "").Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return new MagicLinkRequestResult(MagicLinkRequestOutcome.Unknown, null, null);
        }

        var member = await members.FindByEmailAsync(normalized, ct);
        if (member is null || !member.IsActive)
        {
            return new MagicLinkRequestResult(MagicLinkRequestOutcome.Unknown, null, null);
        }

        var recent = await tokens.CountIssuedSinceAsync(member.Id, now - EmailWindow, ct);
        if (recent >= MaxLinksPerEmail)
        {
            return new MagicLinkRequestResult(MagicLinkRequestOutcome.RateLimited, member, null);
        }

        var token = MagicLinkTokens.Generate();
        var minutes = Math.Max(1, options.MagicLinkMinutes);
        tokens.Add(
            new MagicLinkToken
            {
                MemberId = member.Id,
                TokenHash = MagicLinkTokens.Hash(token),
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(minutes),
            });
        await unitOfWork.SaveChangesAsync(ct);
        return new MagicLinkRequestResult(MagicLinkRequestOutcome.Sent, member, token);
    }

    public async Task<MagicLinkValidationResult> ValidateAsync(string token, CancellationToken ct = default)
    {
        var row = await FindAsync(token, ct);
        if (row is null)
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.NotFound);
        }

        return Classify(row);
    }

    public async Task<MagicLinkValidationResult> ConsumeAsync(string token, CancellationToken ct = default)
    {
        var row = await FindAsync(token, ct);
        if (row is null)
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.NotFound);
        }

        var result = Classify(row);
        if (!result.IsValid)
        {
            return result;
        }

        // Consumo atómico: el repositorio solo marca la fila si UsedAtUtc
        // sigue a null. De dos POST simultáneos solo uno lo consigue: el otro
        // recibe Used aunque su lectura previa viera el token libre.
        var now = time.GetUtcNow().UtcDateTime;
        if (!await tokens.TryMarkUsedAsync(row.Id, now, ct))
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.Used);
        }

        row.UsedAtUtc = now;
        return new MagicLinkValidationResult(true, row.Member, null);
    }

    public Task<int> PurgeExpiredAsync(CancellationToken ct = default) =>
        tokens.DeleteExpiredBeforeAsync(time.GetUtcNow().UtcDateTime - PurgeAfter, ct);

    // Busca por el hash indexado (ya es único). La comparación posterior en
    // tiempo constante protege contra colisiones de la búsqueda.
    private async Task<MagicLinkToken?> FindAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var hash = MagicLinkTokens.Hash(token.Trim());
        var row = await tokens.FindByHashWithMemberAsync(hash, ct);
        if (row is null)
        {
            return null;
        }

        var expected = Encoding.UTF8.GetBytes(row.TokenHash);
        var actual = Encoding.UTF8.GetBytes(hash);
        if (expected.Length != actual.Length
            || !CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            return null;
        }

        return row;
    }

    private MagicLinkValidationResult Classify(MagicLinkToken row)
    {
        var now = time.GetUtcNow().UtcDateTime;
        if (row.UsedAtUtc is not null)
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.Used);
        }

        if (row.ExpiresAtUtc <= now)
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.Expired);
        }

        if (row.Member is null || !row.Member.IsActive)
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.Inactive);
        }

        return new MagicLinkValidationResult(true, row.Member, null);
    }
}
