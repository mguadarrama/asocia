using System.Security.Cryptography;
using System.Text;
using Asocia.Core.Auth;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Asocia.Infrastructure.Auth;

// Tokens de enlace magico: generar, guardar el hash, validar y consumir.
// Nunca se guarda ni se devuelve el token en claro, salvo al generarlo
// para que la pagina componga el email. El token nunca se escribe en el log.
public sealed class MagicLinkService(
    AsociaDbContext db,
    IOptions<AuthOptions> options,
    TimeProvider time) : IMagicLinkService
{
    // Maximo de enlaces por email en cada ventana de 15 minutos.
    public const int MaxLinksPerEmail = 3;

    public static readonly TimeSpan EmailWindow = TimeSpan.FromMinutes(15);

    // Los tokens caducados hace mas de 7 dias se borran.
    public static readonly TimeSpan PurgeAfter = TimeSpan.FromDays(7);

    public async Task<MagicLinkRequestResult> IssueAsync(string normalizedEmail, CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var normalized = (normalizedEmail ?? "").Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return new MagicLinkRequestResult(MagicLinkRequestOutcome.Unknown, null, null);
        }

        var member = await db.Members.FirstOrDefaultAsync(m => m.Email == normalized, ct);
        if (member is null || !member.IsActive)
        {
            return new MagicLinkRequestResult(MagicLinkRequestOutcome.Unknown, null, null);
        }

        var windowStart = now - EmailWindow;
        var recent = await db.MagicLinkTokens.CountAsync(
            t => t.MemberId == member.Id && t.CreatedAtUtc >= windowStart,
            ct);
        if (recent >= MaxLinksPerEmail)
        {
            return new MagicLinkRequestResult(MagicLinkRequestOutcome.RateLimited, member, null);
        }

        var token = MagicLinkTokens.Generate();
        var minutes = Math.Max(1, options.Value.MagicLinkMinutes);
        db.MagicLinkTokens.Add(
            new MagicLinkToken
            {
                MemberId = member.Id,
                TokenHash = MagicLinkTokens.Hash(token),
                CreatedAtUtc = now,
                ExpiresAtUtc = now.AddMinutes(minutes),
            });
        await db.SaveChangesAsync(ct);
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

        // Consumo atomico: el UPDATE condicional solo marca una fila si
        // UsedAtUtc sigue a null. Dos POST simultaneos serializan en el
        // escritor de SQLite y solo uno ve 1 fila afectada: el otro recibe
        // Used aunque su lectura previa viera el token libre.
        var now = time.GetUtcNow().UtcDateTime;
        var claimed = await db.MagicLinkTokens
            .Where(t => t.Id == row.Id && t.UsedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(t => t.UsedAtUtc, now),
                ct);
        if (claimed != 1)
        {
            return new MagicLinkValidationResult(false, null, MagicLinkFailure.Used);
        }

        row.UsedAtUtc = now;
        return new MagicLinkValidationResult(true, row.Member, null);
    }

    public async Task<int> PurgeExpiredAsync(CancellationToken ct = default)
    {
        var limit = time.GetUtcNow().UtcDateTime - PurgeAfter;
        return await db.MagicLinkTokens
            .Where(t => t.ExpiresAtUtc < limit)
            .ExecuteDeleteAsync(ct);
    }

    // Busca por el hash indexado (ya es unico). La comparacion posterior en
    // tiempo constante protege contra colisiones de la busqueda.
    private async Task<MagicLinkToken?> FindAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var hash = MagicLinkTokens.Hash(token.Trim());
        var row = await db.MagicLinkTokens
            .Include(t => t.Member)
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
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
