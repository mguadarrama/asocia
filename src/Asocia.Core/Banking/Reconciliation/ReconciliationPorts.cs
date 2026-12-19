using Asocia.Core.Banking.Matching;
using Asocia.Core.Members;

namespace Asocia.Core.Banking.Reconciliation;

// Puerto de salida de los alias de pagador que aprende la conciliación (el
// texto del ordenante de un socio). Lo implementa EfPayerAliasRepository
// sobre el AsociaDbContext del scope; los cambios se guardan con
// IUnitOfWork. El texto ya va normalizado (PayerTextNormalizer.AliasText)
// y el índice único es (MemberId, Text).
public interface IPayerAliasRepository
{
    Task<bool> ExistsAsync(int memberId, string text, CancellationToken ct = default);

    // El alias con seguimiento, o null.
    Task<MemberPayerAlias?> FindAsync(int memberId, string text, CancellationToken ct = default);

    void Add(MemberPayerAlias alias);

    void Remove(MemberPayerAlias alias);
}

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
