using Asocia.Core.Fees;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Fees;

// Lógica pura del planificador mensual, sin base de datos.
public sealed class RecurringFeePlannerTests
{
    // Mes objetivo con pendiente: se elige ese.
    [Fact]
    public void Suggest_TargetPending_ChoosesTarget()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 1, 1), 11, 150, 150),
            new(new DateOnly(2027, 2, 1), 12, 150, 150),
        };

        var suggested = RecurringFeePlanner.Suggest(new DateOnly(2027, 2, 3), 5, charges, 150);

        Assert.Equal(new DateOnly(2027, 2, 1), suggested.PeriodStart);
        Assert.Equal(12, suggested.ChargeId);
        Assert.Equal(150, suggested.PendingAmount);
    }

    // Pago en los últimos días con adelanto: el mes siguiente.
    [Fact]
    public void Suggest_LatePayment_ChoosesNextMonth()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 3, 1), 13, 150, 0),
            new(new DateOnly(2027, 4, 1), 14, 150, 150),
        };

        var suggested = RecurringFeePlanner.Suggest(new DateOnly(2027, 3, 29), 5, charges, 150);

        Assert.Equal(new DateOnly(2027, 4, 1), suggested.PeriodStart);
        Assert.Equal(14, suggested.ChargeId);
    }

    // Objetivo pagado: el pendiente más antiguo.
    [Fact]
    public void Suggest_TargetPaid_ChoosesOldestPending()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 1, 1), 11, 150, 150),
            new(new DateOnly(2027, 4, 1), 14, 150, 0),
        };

        var suggested = RecurringFeePlanner.Suggest(new DateOnly(2027, 4, 3), 5, charges, 150);

        Assert.Equal(new DateOnly(2027, 1, 1), suggested.PeriodStart);
        Assert.Equal(11, suggested.ChargeId);
    }

    // Todo pagado: el primer mes posterior sin cargo (sin ChargeId).
    [Fact]
    public void Suggest_AllPaid_ReturnsMissingMonthWithoutCharge()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 1, 1), 11, 150, 0),
            new(new DateOnly(2027, 2, 1), 12, 150, 0),
        };

        var suggested = RecurringFeePlanner.Suggest(new DateOnly(2027, 2, 3), 5, charges, 150);

        Assert.Equal(new DateOnly(2027, 3, 1), suggested.PeriodStart);
        Assert.Null(suggested.ChargeId);
        Assert.Equal(150, suggested.PendingAmount);
    }

    // Reparto: primero el mes elegido y después los más antiguos, recortado
    // por el importe.
    [Fact]
    public void PlanPayments_CoversChosenThenOldest()
    {
        var pending = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 1, 1), 11, 150, 150),
            new(new DateOnly(2027, 2, 1), 12, 150, 100),
            new(new DateOnly(2027, 3, 1), 13, 150, 150),
        };

        var plan = RecurringFeePlanner.PlanPayments(new DateOnly(2027, 3, 1), 300, pending, 150);

        Assert.Equal(
            [(new DateOnly(2027, 3, 1), 13), (new DateOnly(2027, 1, 1), 11)],
            plan.Select(p => (p.PeriodStart, p.ChargeId)));
        Assert.Equal([150, 150], plan.Select(p => p.PayAmount));
    }

    // Opciones: mes de referencia (noviembre) y los 6 anteriores.
    [Fact]
    public void Options_November_IncludesMayToNovember()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 5, 1), 11, 60, 60),
            new(new DateOnly(2027, 11, 1), 12, 60, 60),
        };

        var options = RecurringFeePlanner.Options(
            charges, 60, new DateOnly(2027, 11, 15), 5, new DateOnly(2027, 1, 10));

        Assert.Equal(
            [
                new DateOnly(2027, 5, 1), new DateOnly(2027, 6, 1), new DateOnly(2027, 7, 1),
                new DateOnly(2027, 8, 1), new DateOnly(2027, 9, 1), new DateOnly(2027, 10, 1),
                new DateOnly(2027, 11, 1),
            ],
            options.Select(o => o.PeriodStart));
    }

    // Alta en septiembre: sin meses anteriores a septiembre.
    [Fact]
    public void Options_JoinedSeptember_HasNoEarlierMonths()
    {
        var options = RecurringFeePlanner.Options(
            [], 60, new DateOnly(2027, 11, 15), 5, new DateOnly(2027, 9, 5));

        Assert.Equal(
            [new DateOnly(2027, 9, 1), new DateOnly(2027, 10, 1), new DateOnly(2027, 11, 1)],
            options.Select(o => o.PeriodStart));
    }

    // Un pendiente de hace 10 meses aparece aunque quede fuera de la ventana.
    [Fact]
    public void Options_OldPending_IsIncluded()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 1, 1), 11, 60, 60),
            new(new DateOnly(2027, 11, 1), 12, 60, 60),
        };

        var options = RecurringFeePlanner.Options(
            charges, 60, new DateOnly(2027, 11, 15), 5, new DateOnly(2026, 12, 1));

        Assert.Contains(new DateOnly(2027, 1, 1), options.Select(o => o.PeriodStart));
        Assert.Contains(new DateOnly(2027, 11, 1), options.Select(o => o.PeriodStart));
    }

    // Un mes pagado sale en la lista (la vista lo deshabilita).
    [Fact]
    public void Options_PaidMonth_IsIncludedAsPaid()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 10, 1), 11, 60, 0),
            new(new DateOnly(2027, 11, 1), 12, 60, 60),
        };

        var options = RecurringFeePlanner.Options(
            charges, 60, new DateOnly(2027, 11, 15), 5, new DateOnly(2027, 1, 10));

        var october = options.Single(o => o.PeriodStart == new DateOnly(2027, 10, 1));
        Assert.True(october.Exists);
        Assert.Equal(0, october.Pending);
    }

    // Sin futuros, salvo la excepción del sugerido posterior.
    [Fact]
    public void Options_NoFutureMonths_UnlessSuggested()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 10, 1), 11, 60, 60),
            new(new DateOnly(2027, 11, 1), 12, 60, 60),
        };

        var options = RecurringFeePlanner.Options(
            charges, 60, new DateOnly(2027, 11, 15), 5, new DateOnly(2027, 1, 10));

        Assert.All(options, o => Assert.True(o.PeriodStart <= new DateOnly(2027, 11, 1)));
    }

    // Todo pagado: el sugerido posterior se incluye aunque sea futuro.
    [Fact]
    public void Options_AllPaid_IncludesSuggestedFutureMonth()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 10, 1), 11, 60, 0),
            new(new DateOnly(2027, 11, 1), 12, 60, 0),
        };

        var options = RecurringFeePlanner.Options(
            charges, 60, new DateOnly(2027, 11, 15), 5, new DateOnly(2027, 1, 10));

        Assert.Contains(new DateOnly(2027, 12, 1), options.Select(o => o.PeriodStart));
        Assert.All(options, o => Assert.True(o.PeriodStart <= new DateOnly(2027, 12, 1)));
    }
}
