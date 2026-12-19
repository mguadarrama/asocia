using Asocia.Core.Banking.Matching;
using Asocia.Core.Banking.Reconciliation;
using Asocia.Infrastructure.Persistence;

namespace Asocia.Infrastructure.Banking.Reconciliation;

// IPaymentCandidateQueryService con ReconciliationCandidates, sobre el
// AsociaDbContext del scope.
public sealed class PaymentCandidateQueryService(AsociaDbContext db) : IPaymentCandidateQueryService
{
    public async Task<IReadOnlyList<PaymentCandidate>> LoadAsync(DateOnly today, CancellationToken ct = default) =>
        await ReconciliationCandidates.LoadAsync(db, today, ct);
}
