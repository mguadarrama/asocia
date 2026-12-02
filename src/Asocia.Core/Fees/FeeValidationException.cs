namespace Asocia.Core.Fees;

// El servicio no devuelve mensajes de error (irian en un solo idioma): lanza
// esta excepcion con los codigos y la pagina los traduce. Extiende
// InvalidOperationException para que «operacion no valida» siga capturandolo
// donde no hace falta el detalle; el contrato es el codigo, nunca el mensaje.
public sealed class FeeValidationException(IReadOnlyList<FeeRuleViolation> violations)
    : InvalidOperationException("La cuota no cumple las reglas del modulo.")
{
    public IReadOnlyList<FeeRuleViolation> Violations { get; } = violations;

    // El primer codigo, comodo para las acciones que solo pueden fallar de
    // una forma.
    public FeeRuleCode Code => Violations[0].Code;
}
