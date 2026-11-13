namespace Asocia.Core.Members;

// Una regla incumplida: el campo (nombre de propiedad de Member, o vacio
// si es global) y el codigo, que la pagina traduce con los .resx.
public sealed record MemberRuleViolation(string Field, MemberRuleCode Code);
