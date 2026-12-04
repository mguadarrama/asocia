namespace Asocia.Core.Audit;

// Una accion que conviene poder revisar despues: quien exporto socios, que
// hizo el administrador o una accion sensible de cualquier cargo. Guarda
// codigos y datos planos; nunca cuerpos de peticion ni datos personales.
public sealed class AuditEntry
{
    public int Id { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    // Quien actuo. Puede quedar a null si la cuenta se borra: el registro se
    // conserva igualmente con los roles que tenia en ese momento.
    public int? ActorMemberId { get; set; }

    // Roles de la sesion separados por comas (Treasurer,Admin...).
    public string ActorRoles { get; set; } = "";

    // Codigo estable de la accion, nunca una frase traducida.
    public string Action { get; set; } = "";

    // Tipo de objetivo (por ejemplo, la plantilla de ruta /members/{id}) y su
    // identificador. Son textos planos, sin datos personales.
    public string? TargetType { get; set; }

    public string? TargetId { get; set; }

    // Dato adicional sin datos personales (por ejemplo, el metodo HTTP).
    public string? Details { get; set; }
}
