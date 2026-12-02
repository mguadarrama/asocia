namespace Asocia.Core.Members;

// Acciones del registro que coordinan varios servicios: el alta y la
// edición de la ficha no son solo guardar el socio, también generan los
// meses de su cuota mensual e invitan al email nuevo. La lógica vive aquí
// para que la página Razor (y mañana la API) solo llamen una vez.
public interface IMemberEnrollmentService
{
    // Alta completa: crea el socio, genera los meses de su cuota mensual y,
    // si el comando lo pide, encola la invitación.
    Task<Member> RegisterAsync(
        MemberRegistrationCommand command, CancellationToken ct = default);

    // Edición completa: guarda la ficha y la cuota mensual, genera los meses
    // que falten si la cuota o el alta cambian e invita al email nuevo cuando
    // el comando lo pide y el email ha cambiado.
    Task UpdateRegistrationAsync(
        MemberUpdateCommand command, CancellationToken ct = default);
}
