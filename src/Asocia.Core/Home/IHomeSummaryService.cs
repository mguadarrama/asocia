using Asocia.Core.Members;

namespace Asocia.Core.Home;

// Resumen de la página de Inicio. Cada bloque solo se rellena si los roles de
// la sesión lo permiten (docs/roles.md, «El menú y la página de Inicio»): así
// el servidor nunca devuelve datos de una parte a la que no se tiene acceso.
public sealed record HomeSummary(
    HomeMemberBlock? Member,
    HomeTreasuryBlock? Treasury,
    HomeSecretaryBlock? Secretary,
    HomeAccountsBlock? Accounts,
    HomeAdminBlock? Admin);

// Lo propio de cualquier socio: sus cuotas pendientes. Es null en una cuenta
// técnica, que no es socio y no tiene cuotas.
public sealed record HomeMemberBlock(int PendingCount, decimal PendingAmount);

// Lo que necesita el tesorero para empezar el día: la cola de ingresos, los
// movimientos sin clasificar, las cuotas vencidas y la última importación.
public sealed record HomeTreasuryBlock(
    int IncomesToReview,
    int UnclassifiedMovements,
    int OverdueCharges,
    decimal OverdueAmount,
    DateTime? LastImportAtUtc);

// Lo que necesita el secretario: movimientos del registro y avisos de RGPD.
public sealed record HomeSecretaryBlock(
    int JoinedLast30Days,
    int LeftLast30Days,
    int ActiveWithoutEmail,
    int FailedInvitations,
    int PendingAnonymizations);

// Cifras del dinero en solo lectura (secretario, presidente y administrador).
public sealed record HomeAccountsBlock(
    decimal BankBalance,
    decimal CashBalance,
    decimal PendingToCollect);

// Estado de la cola de emails, solo para el administrador.
public sealed record HomeAdminBlock(int FailedEmails, int PendingEmails);

// Datos que recibe el servicio: quién pregunta y qué roles tiene su sesión.
public sealed record HomeSummaryRequest(int MemberId, IReadOnlyCollection<AppRole> Roles);

// Construye el resumen de Inicio. La lógica vive aquí (no en el endpoint) para
// poder probarla sin interfaz y reutilizar los servicios que ya calculan cada
// cifra.
public interface IHomeSummaryService
{
    Task<HomeSummary> GetAsync(HomeSummaryRequest request, CancellationToken ct = default);
}
