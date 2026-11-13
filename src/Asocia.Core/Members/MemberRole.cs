namespace Asocia.Core.Members;

public sealed class MemberRole
{
    public int MemberId { get; set; }

    public AppRole Role { get; set; }

    public Member? Member { get; set; }
}
