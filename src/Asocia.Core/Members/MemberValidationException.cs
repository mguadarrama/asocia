namespace Asocia.Core.Members;

// El servicio no devuelve mensajes de error (irian en un solo idioma):
// lanza esta excepcion con los codigos y la pagina los traduce.
public sealed class MemberValidationException(IReadOnlyList<MemberRuleViolation> violations)
    : InvalidOperationException("El socio no cumple las reglas del registro.")
{
    public IReadOnlyList<MemberRuleViolation> Violations { get; } = violations;
}
