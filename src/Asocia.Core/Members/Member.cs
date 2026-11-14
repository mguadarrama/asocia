namespace Asocia.Core.Members;

public sealed class Member
{
    public int Id { get; set; }

    // Los socios siempre tienen número; una cuenta técnica (IsSystemAccount)
    // no es socio y no ocupa número.
    public int? MemberNumber { get; set; }

    // Cuenta técnica: puede entrar con el enlace mágico y administrar la
    // aplicación, pero no es socia (no tiene número, cuota ni cuenta en las
    // asambleas). Solo puede tener el rol Admin.
    public bool IsSystemAccount { get; set; }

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

    private string? _alias;

    // Nombre libre con el que el tesorero reconoce al socio (por ejemplo,
    // la pareja que paga por él). Se guarda recortado; vacío es null.
    public string? Alias
    {
        get => _alias;
        set => _alias = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private string? _coHolderName;

    // Cotitular: solo un dato de la ficha. No es un socio, no tiene email
    // y no puede entrar en la web. Se guarda recortado; vacío es null.
    public string? CoHolderName
    {
        get => _coHolderName;
        set => _coHolderName = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public DateOnly JoinedOn { get; set; }

    public DateOnly? LeftOn { get; set; }

    // Cuota mensual automática del socio. Null = sin cuota mensual.
    public int? RecurringFeeTypeId { get; set; }

    // Importe propio del socio. Null = se usa FeeType.DefaultAmount.
    public decimal? RecurringFeeAmount { get; set; }

    public Fees.FeeType? RecurringFeeType { get; set; }

    public LeaveReason? LeaveReason { get; set; }

    public string? Notes { get; set; }

    public string SecurityStamp { get; set; } = "";

    // Última invitación por email (hora de TimeProvider) y último acceso
    // con un enlace mágico válido. Null si nunca se ha invitado o entrado.
    public DateTime? InvitedAtUtc { get; set; }

    public DateTime? LastLoginAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    // Instante en que se borraron los datos personales (RGPD). Null si el
    // socio conserva sus datos. Una vez anonimizado, la ficha no se edita.
    public DateTime? AnonymizedAtUtc { get; set; }

    public ICollection<MemberRole> Roles { get; set; } = [];

    public ICollection<MemberPayerAlias> PayerAliases { get; set; } = [];

    public bool IsActive => LeftOn is null;

    public bool IsMinorOn(DateOnly date) =>
        BirthDate.HasValue && date < BirthDate.Value.AddYears(18);

    public string FullName => $"{FirstName} {LastName}".Trim();
}
