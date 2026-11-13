namespace Asocia.Core.Members;

// Escrituras del registro de socios. Las paginas validan el formulario,
// llaman aqui y presentan el resultado; otros modulos (cuotas, login)
// reutilizan estos metodos en lugar de tocar Member a mano.
public interface IMemberRegistryService
{
    // Da de alta al socio con su entrada Joined en el historial.
    // Lanza MemberValidationException si incumple alguna regla.
    Task<Member> CreateAsync(Member member, CancellationToken ct = default);

    // Aplica los datos y devuelve los nombres de los campos cambiados
    // (entrada DataChanged, sin valores). Sin cambios no hay entrada.
    Task<IReadOnlyList<string>> UpdateAsync(int memberId, Member values, CancellationToken ct = default);

    // Baja logica: fija fecha y motivo, renueva el SecurityStamp (el
    // socio pierde la sesion) y deja la entrada Left.
    Task LeaveAsync(int memberId, DateOnly leftOn, LeaveReason reason, CancellationToken ct = default);

    // Reingreso: conserva el numero, renueva la fecha de alta y deja
    // la entrada Rejoined.
    Task RejoinAsync(int memberId, DateOnly joinedOn, CancellationToken ct = default);

    // Primera fase de la importacion: valida sin guardar nada.
    Task<MemberImportPreview> PreviewImportAsync(string content, CancellationToken ct = default);

    // Segunda fase: inserta todas las filas validas en una transaccion.
    // Devuelve cuantos socios ha importado.
    Task<int> CommitImportAsync(MemberImportPreview preview, CancellationToken ct = default);
}
