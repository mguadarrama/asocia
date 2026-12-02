namespace Asocia.Core.Fees;

// Una regla incumplida: el campo del formulario (o vacio si es global) y el
// codigo, que la pagina traduce con los .resx.
public sealed record FeeRuleViolation(string Field, FeeRuleCode Code);
