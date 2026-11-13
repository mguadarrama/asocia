namespace Asocia.Core.Members;

public sealed class MemberHistoryEntry
{
    public int Id { get; set; }

    public int MemberId { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public MemberHistoryKind Kind { get; set; }

    // En lenguaje neutro: que campos han cambiado, no los valores.
    public string? Details { get; set; }

    public int? ByMemberId { get; set; }

    public Member? Member { get; set; }
}
