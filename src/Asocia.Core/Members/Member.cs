namespace Asocia.Core.Members;

public sealed class Member
{
    public int Id { get; set; }

    public int MemberNumber { get; set; }

    public string FirstName { get; set; } = "";

    public string LastName { get; set; } = "";

    private string? _email;

    // Sin email no hay login. Se guarda en minusculas y sin espacios.
    public string? Email
    {
        get => _email;
        set => _email = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
    }

    public string? Phone { get; set; }

    public string? NationalId { get; set; }

    public DateOnly? BirthDate { get; set; }

    public string? Address { get; set; }

    public string? PreferredCulture { get; set; }

    public DateOnly JoinedOn { get; set; }

    public DateOnly? LeftOn { get; set; }

    public LeaveReason? LeaveReason { get; set; }

    public string? Notes { get; set; }

    public string SecurityStamp { get; set; } = "";

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public ICollection<MemberRole> Roles { get; set; } = [];

    public ICollection<MemberPayerAlias> PayerAliases { get; set; } = [];

    public bool IsActive => LeftOn is null;

    public bool IsMinorOn(DateOnly date) =>
        BirthDate.HasValue && date < BirthDate.Value.AddYears(18);

    public string FullName => $"{FirstName} {LastName}".Trim();
}
