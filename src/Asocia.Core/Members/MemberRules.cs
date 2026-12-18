using System.ComponentModel.DataAnnotations;

namespace Asocia.Core.Members;

// Reglas puras del registro (sin base de datos): la unicidad la comprueba
// el servicio. Las usan las paginas (para el formulario) y el servicio
// (como invariante, para quien lo llame desde otro modulo).
public static class MemberRules
{
    public static IReadOnlyList<MemberRuleViolation> ValidateMember(Member member, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(member);

        var violations = new List<MemberRuleViolation>();

        // Un socio siempre tiene número; una cuenta técnica nunca lo usa.
        if (!member.IsSystemAccount && member.MemberNumber is not > 0)
        {
            violations.Add(new(nameof(Member.MemberNumber), MemberRuleCode.NumberOutOfRange));
        }

        CheckRequired(violations, member.FirstName, nameof(Member.FirstName), 100);
        CheckRequired(violations, member.LastName, nameof(Member.LastName), 150);
        CheckOptional(violations, member.Phone, nameof(Member.Phone), 30);
        CheckOptional(violations, member.NationalId, nameof(Member.NationalId), 20);
        CheckOptional(violations, member.Alias, nameof(Member.Alias), 100);
        CheckOptional(violations, member.CoHolderName, nameof(Member.CoHolderName), 200);
        CheckOptional(violations, member.Notes, nameof(Member.Notes), 2000);

        // Sin email no hay login: es obligatorio en alta, edición,
        // readmisión e importación.
        if (member.Email is null)
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.EmailRequired));
        }
        else if (member.Email.Length > 254)
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.TooLong));
        }
        else if (!new EmailAddressAttribute().IsValid(member.Email))
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.InvalidEmail));
        }

        if (member.JoinedOn > today)
        {
            violations.Add(new(nameof(Member.JoinedOn), MemberRuleCode.JoinedInFuture));
        }

        return violations;
    }

    public static IReadOnlyList<MemberRuleViolation> ValidateLeave(Member member, DateOnly leftOn, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(member);

        var violations = new List<MemberRuleViolation>();
        if (leftOn > today)
        {
            violations.Add(new(nameof(Member.LeftOn), MemberRuleCode.LeftInFuture));
        }

        if (leftOn < member.JoinedOn)
        {
            violations.Add(new(nameof(Member.LeftOn), MemberRuleCode.LeftBeforeJoined));
        }

        return violations;
    }

    public static IReadOnlyList<MemberRuleViolation> ValidateRejoin(DateOnly joinedOn, DateOnly today) =>
        joinedOn > today
            ? [new(nameof(Member.JoinedOn), MemberRuleCode.JoinedInFuture)]
            : [];

    // Una ficha anonimizada no se puede volver a editar, ni dar de baja,
    // ni corregir la baja, ni readmitir: no quedan datos personales que
    // cambiar y readmitirla reutilizaría el email anónimo.
    public static void EnsureNotAnonymized(Member member)
    {
        ArgumentNullException.ThrowIfNull(member);

        if (member.AnonymizedAtUtc is not null)
        {
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.Anonymized)]);
        }
    }

    // Recorta los textos y deja en null los opcionales vacíos antes de
    // validar y guardar.
    public static void Normalize(Member member)
    {
        ArgumentNullException.ThrowIfNull(member);

        member.FirstName = member.FirstName?.Trim() ?? "";
        member.LastName = member.LastName?.Trim() ?? "";

        // El setter normaliza el email (minúsculas, sin espacios): se vuelve
        // a asignar por si el valor llegó sin pasar por él.
        member.Email = member.Email;
        member.Phone = BlankToNull(member.Phone);
        member.NationalId = BlankToNull(member.NationalId);
        member.Alias = BlankToNull(member.Alias);
        member.CoHolderName = BlankToNull(member.CoHolderName);
        member.Notes = BlankToNull(member.Notes);
    }

    public static string? BlankToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // La longitud se mide sin los espacios de los extremos.
    public static void CheckRequired(
        List<MemberRuleViolation> violations, string value, string field, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(violations);

        if (string.IsNullOrWhiteSpace(value))
        {
            violations.Add(new(field, MemberRuleCode.Required));
        }
        else if (value.Trim().Length > maxLength)
        {
            violations.Add(new(field, MemberRuleCode.TooLong));
        }
    }

    public static void CheckOptional(
        List<MemberRuleViolation> violations, string? value, string field, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(violations);

        if (!string.IsNullOrWhiteSpace(value) && value.Trim().Length > maxLength)
        {
            violations.Add(new(field, MemberRuleCode.TooLong));
        }
    }
}
