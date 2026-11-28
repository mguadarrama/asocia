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

    // Un socio con 200 € que debe febrero a mayo y transfiere 800 € el 3 de
    // junio: se propone febrero (el atraso más antiguo) y el reparto cubre
    // febrero, marzo, abril y mayo; junio queda pendiente.
    [Fact]
    public void Suggest_ArrearsCovered_ChoosesOldestPendingAndStartsThere()
    {
        var charges = Arrears(amount: 200);

        var suggested = RecurringFeePlanner.Suggest(
            new DateOnly(2027, 6, 3), 5, charges, 200, amount: 800);

        Assert.Equal(new DateOnly(2027, 2, 1), suggested.PeriodStart);
        Assert.Equal(12, suggested.ChargeId);

        var plan = RecurringFeePlanner.PlanPayments(
            suggested.PeriodStart, 800, charges, 200);

        Assert.Equal(
            [
                new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1),
                new DateOnly(2027, 4, 1), new DateOnly(2027, 5, 1),
            ],
            plan.Select(p => p.PeriodStart));
        Assert.Equal([200, 200, 200, 200], plan.Select(p => p.PayAmount));
    }

    // Con atrasos pero pagando una sola cuota, se sigue proponiendo el mes
    // de referencia: el importe no cubre más de un mes.
    [Fact]
    public void Suggest_ArrearsSingleMonth_ChoosesTarget()
    {
        var charges = Arrears(amount: 200);

        var suggested = RecurringFeePlanner.Suggest(
            new DateOnly(2027, 6, 3), 5, charges, 200, amount: 200);

        Assert.Equal(new DateOnly(2027, 6, 1), suggested.PeriodStart);
        Assert.Equal(16, suggested.ChargeId);
    }

    // Sin atrasos, un importe de varios meses sigue proponiendo el mes de
    // referencia y el reparto avanza al mes siguiente.
    [Fact]
    public void Suggest_NoArrearsMultipleMonths_ChoosesTarget()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 5, 1), 15, 200, 0),
            new(new DateOnly(2027, 6, 1), 16, 200, 200),
            new(new DateOnly(2027, 7, 1), 17, 200, 200),
        };

        var suggested = RecurringFeePlanner.Suggest(
            new DateOnly(2027, 6, 3), 5, charges, 200, amount: 400);

        Assert.Equal(new DateOnly(2027, 6, 1), suggested.PeriodStart);

        var plan = RecurringFeePlanner.PlanPayments(suggested.PeriodStart, 400, charges, 200);

        Assert.Equal(
            [new DateOnly(2027, 6, 1), new DateOnly(2027, 7, 1)],
            plan.Select(p => p.PeriodStart));
        Assert.Equal([200, 200], plan.Select(p => p.PayAmount));
    }

    // Con atrasos y 300 € se propone febrero: febrero queda pagado y marzo
    // a medias, con los 100 restantes.
    [Fact]
    public void Suggest_ArrearsCoveringMonthAndHalf_StartsAtOldest()
    {
        var charges = Arrears(amount: 200);

        var suggested = RecurringFeePlanner.Suggest(
            new DateOnly(2027, 6, 3), 5, charges, 200, amount: 300);

        Assert.Equal(new DateOnly(2027, 2, 1), suggested.PeriodStart);

        var plan = RecurringFeePlanner.PlanPayments(suggested.PeriodStart, 300, charges, 200);

        Assert.Equal(
            [new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1)],
            plan.Select(p => p.PeriodStart));
        Assert.Equal([200, 100], plan.Select(p => p.PayAmount));
    }

    // «Más de un mes» se mide contra lo pendiente del mes de referencia, no
    // contra un importe fijo: con 151 € no se adelanta el mes y con 152 sí;
    // igual con 152 y 153.
    [Fact]
    public void Suggest_Comparison_UsesReferencePending()
    {
        var charges151 = Arrears(amount: 151);
        Assert.Equal(
            new DateOnly(2027, 6, 1),
            RecurringFeePlanner.Suggest(new DateOnly(2027, 6, 3), 5, charges151, 151, amount: 151).PeriodStart);
        Assert.Equal(
            new DateOnly(2027, 2, 1),
            RecurringFeePlanner.Suggest(new DateOnly(2027, 6, 3), 5, charges151, 151, amount: 152).PeriodStart);

        var charges152 = Arrears(amount: 152);
        Assert.Equal(
            new DateOnly(2027, 6, 1),
            RecurringFeePlanner.Suggest(new DateOnly(2027, 6, 3), 5, charges152, 152, amount: 152).PeriodStart);
        Assert.Equal(
            new DateOnly(2027, 2, 1),
            RecurringFeePlanner.Suggest(new DateOnly(2027, 6, 3), 5, charges152, 152, amount: 153).PeriodStart);
    }

    // Sin importe (el cobro en efectivo), se mantiene el mes de referencia
    // aunque haya atrasos.
    [Fact]
    public void Suggest_WithoutAmount_KeepsTarget()
    {
        var charges = Arrears(amount: 200);

        var suggested = RecurringFeePlanner.Suggest(new DateOnly(2027, 6, 3), 5, charges, 200);

        Assert.Equal(new DateOnly(2027, 6, 1), suggested.PeriodStart);
    }

    // Enero pagado y febrero a junio pendientes, 200 € cada uno.
    // Si el mes de referencia todavía no tiene fila, cuenta como una cuota
    // virtual de currentAmount: un pago de un solo mes se propone ahí y no
    // en un atraso anterior.
    [Fact]
    public void Suggest_TargetWithoutRow_ChoosesTarget()
    {
        var january = new DateOnly(2027, 1, 1);
        var february = new DateOnly(2027, 2, 1);
        var charges = new List<MonthlyChargeInput> { new(january, 1, 10, 10) };

        var suggested = RecurringFeePlanner.Suggest(
            february.AddDays(2), 0, charges, 10m, amount: 10m);

        Assert.Equal(february, suggested.PeriodStart);
        Assert.Null(suggested.ChargeId);
        Assert.Equal(10m, suggested.PendingAmount);
    }

    // Y si el pago da para más de un mes, con el mes de referencia todavía
    // sin fila, sigue mandando el atraso más antiguo (tarea 050).
    [Fact]
    public void Suggest_TargetWithoutRow_ButAmountCoversArrears_ChoosesOldest()
    {
        var january = new DateOnly(2027, 1, 1);
        var february = new DateOnly(2027, 2, 1);
        var charges = new List<MonthlyChargeInput> { new(january, 2, 10, 10) };

        var suggested = RecurringFeePlanner.Suggest(
            february.AddDays(2), 0, charges, 10m, amount: 20m);

        Assert.Equal(january, suggested.PeriodStart);
        Assert.Equal(2, suggested.ChargeId);
    }

    private static List<MonthlyChargeInput> Arrears(decimal amount) =>
    [
        new(new DateOnly(2027, 1, 1), 11, amount, 0),
        new(new DateOnly(2027, 2, 1), 12, amount, amount),
        new(new DateOnly(2027, 3, 1), 13, amount, amount),
        new(new DateOnly(2027, 4, 1), 14, amount, amount),
        new(new DateOnly(2027, 5, 1), 15, amount, amount),
        new(new DateOnly(2027, 6, 1), 16, amount, amount),
    ];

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
