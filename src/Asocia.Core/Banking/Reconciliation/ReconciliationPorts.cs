using Asocia.Core.Banking.Matching;

namespace Asocia.Core.Banking.Reconciliation;

// Los alias de pagador que aprende la conciliación son hijos del agregado
// Member: van por IMemberRepository (PayerAliasExistsAsync,
// FindPayerAliasAsync, AddPayerAlias y RemovePayerAlias).

// Puerto de lectura de los candidatos del emparejador: socios activos (sin
// cuentas técnicas) con sus alias y sus deudas pendientes, por número de
// socio. Lo implementa PaymentCandidateQueryService con EF sobre el mismo
// contexto del scope, así que dentro de una transacción ve lo ya guardado
// en ella.
public interface IPaymentCandidateQueryService
{
    Task<IReadOnlyList<PaymentCandidate>> LoadAsync(DateOnly today, CancellationToken ct = default);
}

// Puerto de lectura de Revisar ingresos (lo implementa
// ReconciliationReviewQueryService con EF): la foto de la página, el
// buscador manual y el estado final de un movimiento. Mismo contrato que
// las lecturas de IReconciliationReviewService.
public interface IReconciliationReviewQueryService
{
    Task<ReconcileList?> LoadAsync(int? accountId, int page, CancellationToken ct = default);

    Task<MemberSearchResult?> SearchMembersAsync(
        int? accountId, int page, int transactionId, string? query, CancellationToken ct = default);

    Task<ReconcileDone?> GetDoneAsync(int transactionId, CancellationToken ct = default);
}
