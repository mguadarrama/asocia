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

    // Opciones: pendientes más los 2 meses siguientes (con Exists=false si
    // no hay cargo).
    [Fact]
    public void Options_PendingPlusTwoFuture()
    {
        var charges = new List<MonthlyChargeInput>
        {
            new(new DateOnly(2027, 1, 1), 11, 150, 0),
            new(new DateOnly(2027, 2, 1), 12, 150, 60),
        };

        var options = RecurringFeePlanner.Options(charges, 150, new DateOnly(2027, 4, 1));

        Assert.Equal(
            [(new DateOnly(2027, 2, 1), true), (new DateOnly(2027, 3, 1), false), (new DateOnly(2027, 4, 1), false)],
            options.Select(o => (o.PeriodStart, o.Exists)));
    }
}
