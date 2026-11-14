using Asocia.Core.Banking.Matching;
using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Banking.Reconciliation;

// Carga los candidatos del emparejador: socios activos con sus alias y sus
// deudas pendientes (no anuladas y con pendiente mayor que cero, calculado
// con FeeChargeStatusCalculator). Una sola llamada por petición: la página
// y la confirmación masiva la comparten, en lugar de ir a la base de datos
// una vez por fila.
public static class ReconciliationCandidates
{
    public static async Task<List<PaymentCandidate>> LoadAsync(
        AsociaDbContext db,
        DateOnly today,
        CancellationToken ct = default)
    {
        // Solo socios de verdad: una cuenta técnica no cobra cuotas y no
        // debe salir ni en el emparejador ni en el buscador «Otro socio».
        var members = await db.Members
            .AsNoTracking()
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null)
            .Include(m => m.PayerAliases)
            .OrderBy(m => m.MemberNumber)
            .ToListAsync(ct);

        var memberIds = members.Select(m => m.Id).ToList();
        var charges = await db.FeeCharges
            .AsNoTracking()
            .Include(c => c.Payments)
            .Where(c => memberIds.Contains(c.MemberId) && c.CancelledAtUtc == null)
            .OrderBy(c => c.DueDate)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

        var byMember = charges
            .GroupBy(c => c.MemberId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(c => (Charge: c, State: FeeChargeStatusCalculator.Compute(c, c.Payments, today)))
                    .Where(x => x.State.PendingAmount > 0)
                    .Select(x => new CandidateCharge(
                        x.Charge.Id,
                        x.Charge.Concept,
                        x.State.PendingAmount,
                        x.Charge.DueDate))
                    .ToList());

        return members
            .Select(m => new PaymentCandidate(
                m.Id,
                // Un socio activo siempre tiene número (lo exige el
                // registro); una cuenta técnica ya se ha filtrado arriba.
                m.MemberNumber ?? 0,
                m.FirstName,
                m.LastName,
                m.PayerAliases.Select(a => a.Text).ToList(),
                byMember.TryGetValue(m.Id, out var debts) ? debts : []))
            .ToList();
    }
}
