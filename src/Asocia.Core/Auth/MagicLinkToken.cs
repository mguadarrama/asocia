namespace Asocia.Core.Auth;

// El token nunca se guarda en claro, solo su hash SHA-256 en hex.
public sealed class MagicLinkToken
{
    public int Id { get; set; }

    public int MemberId { get; set; }

    public string TokenHash { get; set; } = "";

    public DateTime CreatedAtUtc { get; set; }

    public DateTime ExpiresAtUtc { get; set; }

    public DateTime? UsedAtUtc { get; set; }

    public Members.Member? Member { get; set; }
}
