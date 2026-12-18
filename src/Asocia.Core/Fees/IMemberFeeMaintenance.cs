namespace Asocia.Core.Fees;

// Puerto mínimo de Fees para los casos de uso de Members (tarea 272): lo
// que el alta, la baja y el reingreso necesitan de las cuotas. Lo
// implementa EfMemberFeeMaintenance sobre el AsociaDbContext del scope, así
// que sus cambios caen dentro de la transacción del caso de uso que lo
// llama. La tarea 273 lo puede sustituir por IFeeChargeRepository.
public interface IMemberFeeMaintenance
{
    // Cierto si el tipo existe, está activo y es periódico mensual: los
    // únicos que se pueden poner como cuota mensual de un socio.
    Task<bool> IsActiveMonthlyFeeTypeAsync(int feeTypeId, CancellationToken ct = default);

    // Anula (con FeeCancelReasons.AfterLeave) los meses de cuota del socio
    // posteriores al mes de la baja que no están anulados ni tienen pagos.
    // Los que tienen dinero encima se quedan.
    Task CancelMonthlyChargesAfterLeaveAsync(int memberId, DateOnly leftOn, CancellationToken ct = default);

    // Rehabilita los meses que anuló una baja y vuelven a estar dentro del
    // periodo de alta (desde el mes de joinedOn hasta el de leftOn, si lo
    // hay), salvo que ese mes ya tenga otra cuota activa. Una cuota anulada
    // a mano no se toca. Los cambios se guardan con IUnitOfWork.
    Task ReactivateMonthlyChargesWithinMembershipAsync(
        int memberId, DateOnly joinedOn, DateOnly? leftOn, CancellationToken ct = default);
}
