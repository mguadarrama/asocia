using Asocia.Core.Fees;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// Lecturas de los tipos de cuota, con proyecciones y sin seguimiento. Las
// escrituras están en el caso de uso FeeTypeService de Core.
public sealed class FeeTypeQueryService(AsociaDbContext db) : IFeeTypeQueryService
{
    public async Task<FeeTypeList> ListAsync(bool showAll, CancellationToken ct = default)
    {
        var query = db.FeeTypes.AsNoTracking().OrderBy(t => t.Name).AsQueryable();
        if (!showAll)
        {
            query = query.Where(t => t.IsActive);
        }

        var items = await query.Select(t => new FeeTypeSummary
        {
            Id = t.Id,
            Name = t.Name,
            Kind = t.Kind,
            Period = t.Period,
            DefaultAmount = t.DefaultAmount,
            IsActive = t.IsActive,
        }).ToListAsync(ct);

        // Socios activos sin cuota mensual, para el botón de asignación
        // masiva de cada tipo mensual.
        var withoutFee = await db.Members
            .OnlyRealMembers()
            .CountAsync(m => m.LeftOn == null && m.RecurringFeeTypeId == null, ct);

        return new FeeTypeList(items, withoutFee);
    }

    public async Task<FeeTypeValues?> GetAsync(
        int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await db.FeeTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == feeTypeId, ct);

        return feeType is null
            ? null
            : new FeeTypeValues(
                feeType.Id,
                feeType.Name,
                feeType.Kind,
                feeType.Period,
                feeType.DefaultAmount,
                feeType.Description,
                feeType.DueDay,
                feeType.EarlyPaymentDays);
    }
}
