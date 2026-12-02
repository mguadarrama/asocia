using Asocia.Core.Fees;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Fees;

// Lecturas y acciones de los tipos de cuota. Las reglas del formulario
// (periodicidad, importe, vencimiento y dias de adelanto) viven aqui: la
// pagina solo recoge la entrada y traduce los codigos.
public sealed class FeeTypeService(
    AsociaDbContext db,
    TimeProvider time,
    IAssociationSettingsProvider settings,
    IRecurringFeeService recurring) : IFeeTypeService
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

        // Socios activos sin cuota mensual, para el boton de asignacion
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

    public async Task<FeeTypeSummary> CreateAsync(
        FeeTypeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var values = Validate(command);
        var feeType = new FeeType { IsActive = true };
        Apply(feeType, values);
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync(ct);
        return ToSummary(feeType);
    }

    public async Task<FeeTypeSummary> UpdateAsync(
        int feeTypeId, FeeTypeCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, ct)
            ?? throw new KeyNotFoundException($"No existe el tipo de cuota {feeTypeId}.");

        var values = Validate(command);
        Apply(feeType, values);
        await db.SaveChangesAsync(ct);
        return ToSummary(feeType);
    }

    public async Task ToggleActiveAsync(int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, ct);
        if (feeType is null)
        {
            return;
        }

        feeType.IsActive = !feeType.IsActive;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, ct);
        if (feeType is null)
        {
            return;
        }

        // Un tipo que ya tiene cuotas no se borra: se desactiva, para no
        // dejar cuotas historicas sin su tipo.
        if (await db.FeeCharges.AnyAsync(c => c.FeeTypeId == feeTypeId, ct))
        {
            throw new FeeValidationException([new(string.Empty, FeeRuleCode.TypeHasCharges)]);
        }

        db.FeeTypes.Remove(feeType);
        await db.SaveChangesAsync(ct);
    }

    public async Task<FeeTypeAssignResult> AssignToActiveMembersAsync(
        int feeTypeId, CancellationToken ct = default)
    {
        var feeType = await db.FeeTypes.FirstOrDefaultAsync(t => t.Id == feeTypeId, ct)
            ?? throw new FeeValidationException([new(string.Empty, FeeRuleCode.TypeNotFound)]);

        if (!feeType.IsActive
            || feeType.Kind != FeeKind.Periodic
            || feeType.Period != FeePeriod.Monthly)
        {
            throw new FeeValidationException([new(string.Empty, FeeRuleCode.TypeNotMonthly)]);
        }

        // Las cuentas técnicas no son socios: no reciben cuotas. Solo se toca
        // a los que todavía no tienen cuota mensual (es idempotente).
        var members = await db.Members
            .OnlyRealMembers()
            .Where(m => m.LeftOn == null && m.RecurringFeeTypeId == null)
            .ToListAsync(ct);
        foreach (var member in members)
        {
            member.RecurringFeeTypeId = feeTypeId;
        }

        await db.SaveChangesAsync(ct);

        var today = await FeeClock.TodayAsync(time, settings, ct);
        await recurring.EnsureChargesAsync(today, ct);

        return new FeeTypeAssignResult(members.Count, feeType.Name);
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

    // Normaliza y valida el comando. Devuelve los valores que se guardan
    // (nombre y descripcion ya recortados, y 10/5 en los tipos no mensuales).
    private static NormalizedFeeType Validate(FeeTypeCommand command)
    {
        var violations = new List<FeeRuleViolation>();
        var name = command.Name?.Trim() ?? "";
        if (name.Length == 0)
        {
            violations.Add(new(nameof(FeeTypeCommand.Name), FeeRuleCode.TypeNameRequired));
        }
        else if (name.Length > 200)
        {
            violations.Add(new(nameof(FeeTypeCommand.Name), FeeRuleCode.TypeNameTooLong));
        }

        if (command.Kind == FeeKind.Periodic && command.Period == FeePeriod.None)
        {
            violations.Add(new(nameof(FeeTypeCommand.Period), FeeRuleCode.TypePeriodRequired));
        }
        else if (command.Kind != FeeKind.Periodic && command.Period != FeePeriod.None)
        {
            violations.Add(new(nameof(FeeTypeCommand.Period), FeeRuleCode.TypePeriodMustBeNone));
        }

        if (command.DefaultAmount <= 0)
        {
            violations.Add(new(
                nameof(FeeTypeCommand.DefaultAmount), FeeRuleCode.TypeAmountPositive));
        }
        else if (MoneyRules.HasMoreThanTwoDecimals(command.DefaultAmount))
        {
            violations.Add(new(
                nameof(FeeTypeCommand.DefaultAmount), FeeRuleCode.TypeAmountTooManyDecimals));
        }

        var description = command.Description?.Trim();
        if ((description?.Length ?? 0) > 1000)
        {
            violations.Add(new(
                nameof(FeeTypeCommand.Description), FeeRuleCode.TypeDescriptionTooLong));
        }

        var monthly = command.Kind == FeeKind.Periodic && command.Period == FeePeriod.Monthly;
        if (monthly)
        {
            if (command.DueDay is < 1 or > 28)
            {
                violations.Add(new(nameof(FeeTypeCommand.DueDay), FeeRuleCode.TypeDueDayRange));
            }

            if (command.EarlyPaymentDays is < 0 or > 15)
            {
                violations.Add(new(
                    nameof(FeeTypeCommand.EarlyPaymentDays), FeeRuleCode.TypeEarlyPaymentDaysRange));
            }
        }

        if (violations.Count > 0)
        {
            throw new FeeValidationException(violations);
        }

        return new NormalizedFeeType(
            name,
            command.Kind,
            command.Period,
            command.DefaultAmount,
            string.IsNullOrEmpty(description) ? null : description,
            monthly ? command.DueDay : 10,
            monthly ? command.EarlyPaymentDays : 5);
    }

    private static void Apply(FeeType feeType, NormalizedFeeType values)
    {
        feeType.Name = values.Name;
        feeType.Kind = values.Kind;
        feeType.Period = values.Period;
        feeType.DefaultAmount = values.DefaultAmount;
        feeType.Description = values.Description;
        feeType.DueDay = values.DueDay;
        feeType.EarlyPaymentDays = values.EarlyPaymentDays;
    }

    private sealed record NormalizedFeeType(
        string Name,
        FeeKind Kind,
        FeePeriod Period,
        decimal DefaultAmount,
        string? Description,
        int DueDay,
        int EarlyPaymentDays);
}
