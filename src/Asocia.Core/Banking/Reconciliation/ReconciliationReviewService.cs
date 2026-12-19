using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Members;

namespace Asocia.Core.Banking.Reconciliation;

// Caso de uso de Revisar ingresos: la confirmación de un ingreso resuelve
// los cargos (con cuota mensual, el mes elegido o el sugerido, creándolo si
// falta) y llama a IPaymentReconciliationService en la misma transacción.
// Las lecturas de la página se reenvían a IReconciliationReviewQueryService.
public sealed class ReconciliationReviewService(
    IReconciliationReviewQueryService queries,
    IPaymentReconciliationService reconciliation,
    IRecurringFeeService recurring,
    IBankMovementRepository movements,
    IMemberRepository members,
    IFeeTypeRepository feeTypes,
    IUnitOfWork unitOfWork) : IReconciliationReviewService
{
    public Task<ReconcileList?> LoadAsync(int? accountId, int page, CancellationToken ct = default) =>
        queries.LoadAsync(accountId, page, ct);

    public Task<MemberSearchResult?> SearchMembersAsync(
        int? accountId,
        int page,
        int transactionId,
        string? query,
        CancellationToken ct = default) =>
        queries.SearchMembersAsync(accountId, page, transactionId, query, ct);

    public Task<ReconcileDone?> GetDoneAsync(int transactionId, CancellationToken ct = default) =>
        queries.GetDoneAsync(transactionId, ct);

    // El mes que falte y la confirmación del pago van en la misma
    // transacción: si la confirmación falla (por ejemplo, por un exceso sin
    // autorizar), no queda ningún cargo creado a medias.
    public async Task ConfirmAsync(ReconcileConfirmCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var chargeIds = await ResolveChargeIdsAsync(command, ct);
        await reconciliation.ConfirmAsync(
            command.TransactionId,
            command.MemberId,
            chargeIds,
            command.LearnAlias,
            command.ReviewerMemberId,
            command.AllowOverpayment,
            ct);
        await transaction.CommitAsync(ct);
    }

    // Ordena los cargos para confirmar: con cuota mensual, el mes elegido (o
    // el sugerido) más su reparto; sin ella, los indicados a mano.
    private async Task<IReadOnlyList<int>> ResolveChargeIdsAsync(
        ReconcileConfirmCommand command, CancellationToken ct)
    {
        var transaction = await movements.FindAsync(command.TransactionId, ct)
            ?? throw new ReconciliationException(
                ReconciliationErrorCode.TransactionNotFound,
                $"No existe el movimiento {command.TransactionId}.");

        var explicitIds = command.ChargeIds
            .Concat(command.ExtraChargeIds)
            .Distinct()
            .ToList();
        if (!await HasValidMonthlyFeeAsync(command.MemberId, ct))
        {
            if (explicitIds.Count == 0)
            {
                throw new ReconciliationException(
                    ReconciliationErrorCode.NoChargesGiven,
                    "El socio no tiene cuota mensual asignada.");
            }

            return explicitIds;
        }

        var month = command.ChosenMonth is { } chosen
            ? new DateOnly(chosen.Year, chosen.Month, 1)
            : (await recurring.SuggestMonthAsync(
                command.MemberId, transaction.BookingDate, transaction.Amount, ct)).PeriodStart;

        var order = (await recurring.OrderChargesForAmountAsync(
            command.MemberId, month, transaction.Amount, ct)).ToList();
        order.AddRange(explicitIds.Where(id => !order.Contains(id)));
        return order;
    }

    // Cuota mensual válida: el socio tiene asignado un tipo activo y mensual.
    private async Task<bool> HasValidMonthlyFeeAsync(int memberId, CancellationToken ct)
    {
        var member = await members.FindAsync(memberId, ct);
        if (member?.RecurringFeeTypeId is not { } feeTypeId)
        {
            return false;
        }

        return await feeTypes.FindAsync(feeTypeId, ct) is { IsActive: true, Period: FeePeriod.Monthly };
    }
}
