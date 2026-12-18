using Asocia.Core.Common;
using Asocia.Core.Members;
using Asocia.Core.Settings;

namespace Asocia.Core.Fees;

// Caso de uso de los tipos de cuota. Las reglas del formulario
// (periodicidad, importe, vencimiento y días de adelanto) están en
// FeeRules.NormalizeFeeType; las lecturas se reenvían a
// IFeeTypeQueryService.
public sealed class FeeTypeService(
    IFeeTypeRepository feeTypes,
    IFeeChargeRepository charges,
    IMemberRepository members,
    IFeeTypeQueryService queries,
    IUnitOfWork unitOfWork,
    IAssociationClock clock,
    IRecurringFeeService recurring) : IFeeTypeService
{
    public Task<FeeTypeList> ListAsync(bool showAll, CancellationToken ct = default) =>
        queries.ListAsync(showAll, ct);

    public Task<FeeTypeValues?> GetAsync(int feeTypeId, CancellationToken ct = default) =>
        queries.GetAsync(feeTypeId, ct);

    public async Task<FeeTypeSummary> CreateAsync(
        FeeTypeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var values = FeeRules.NormalizeFeeType(command);
        var feeType = new FeeType { IsActive = true };
        feeType.Apply(values);
        feeTypes.Add(feeType);
        await unitOfWork.SaveChangesAsync(ct);
        return ToSummary(feeType);
    }

    public async Task<FeeTypeSummary> UpdateAsync(
        int feeTypeId, FeeTypeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var feeType = await feeTypes.FindAsync(feeTypeId, ct)
            ?? throw new KeyNotFoundException($"No existe el tipo de cuota {feeTypeId}.");

        var values = FeeRules.NormalizeFeeType(command);
        feeType.Apply(values);
        await unitOfWork.SaveChangesAsync(ct);
        return ToSummary(feeType);
    }

    public async Task ToggleActiveAsync(int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await feeTypes.FindAsync(feeTypeId, ct);
        if (feeType is null)
        {
            return;
        }

        feeType.IsActive = !feeType.IsActive;
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await feeTypes.FindAsync(feeTypeId, ct);
        if (feeType is null)
        {
            return;
        }

        // Un tipo que ya tiene cuotas no se borra: se desactiva, para no
        // dejar cuotas históricas sin su tipo.
        if (await charges.AnyForFeeTypeAsync(feeTypeId, ct))
        {
            throw new FeeValidationException([new(string.Empty, FeeRuleCode.TypeHasCharges)]);
        }

        feeTypes.Remove(feeType);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<FeeTypeAssignResult> AssignToActiveMembersAsync(
        int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await feeTypes.FindAsync(feeTypeId, ct)
            ?? throw new FeeValidationException([new(string.Empty, FeeRuleCode.TypeNotFound)]);

        if (!FeeRules.IsAssignableMonthlyFeeType(feeType))
        {
            throw new FeeValidationException([new(string.Empty, FeeRuleCode.TypeNotMonthly)]);
        }

        // Las cuentas técnicas no son socios: no reciben cuotas. Solo se toca
        // a los que todavía no tienen cuota mensual (es idempotente).
        var withoutFee = await members.ListActiveRealMembersWithoutRecurringFeeAsync(ct);
        foreach (var member in withoutFee)
        {
            member.RecurringFeeTypeId = feeTypeId;
        }

        await unitOfWork.SaveChangesAsync(ct);

        var today = await clock.TodayAsync(ct);
        await recurring.EnsureChargesAsync(today, ct);

        return new FeeTypeAssignResult(withoutFee.Count, feeType.Name);
    }

    private static FeeTypeSummary ToSummary(FeeType feeType) =>
        new()
        {
            Id = feeType.Id,
            Name = feeType.Name,
            Kind = feeType.Kind,
            Period = feeType.Period,
            DefaultAmount = feeType.DefaultAmount,
            IsActive = feeType.IsActive,
        };
}
