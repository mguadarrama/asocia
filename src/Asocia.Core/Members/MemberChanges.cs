namespace Asocia.Core.Members;

// Calcula que campos han cambiado entre dos versiones de un socio.
// En el historial se guardan los nombres de los campos, nunca los valores,
// para no copiar datos personales al historial (RGPD).
public static class MemberChanges
{
    public static IReadOnlyList<string> Detect(Member before, Member after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var changed = new List<string>();
        if (before.MemberNumber != after.MemberNumber)
        {
            changed.Add(nameof(Member.MemberNumber));
        }

        if (!string.Equals(before.FirstName, after.FirstName, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.FirstName));
        }

        if (!string.Equals(before.LastName, after.LastName, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.LastName));
        }

        if (!string.Equals(before.Email, after.Email, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.Email));
        }

        if (!string.Equals(before.Phone, after.Phone, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.Phone));
        }

        if (!string.Equals(before.NationalId, after.NationalId, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.NationalId));
        }

        if (before.BirthDate != after.BirthDate)
        {
            changed.Add(nameof(Member.BirthDate));
        }

        if (!string.Equals(before.Alias, after.Alias, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.Alias));
        }

        if (!string.Equals(before.CoHolderName, after.CoHolderName, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.CoHolderName));
        }

        if (!string.Equals(before.Address, after.Address, StringComparison.Ordinal))
        {
            changed.Add(nameof(Member.Address));
        }

        if (before.JoinedOn != after.JoinedOn)
        {
            changed.Add(nameof(Member.JoinedOn));
        }

        return changed;
    }
}
