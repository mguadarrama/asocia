using Asocia.Core.Fees;

namespace Asocia.Web.Api.Fees;

// Proyecciones de los records de Core a los DTOs de la API. No cambian
// ningun dato: solo fijan el contrato y evitan que un cambio en un record de
// lectura se cuele sin querer en el cliente generado.
internal static class FeesMapping
{
    public static FeeTypeSummaryResponse ToResponse(this FeeTypeSummary item) =>
        new(item.Id, item.Name, item.Kind, item.Period, item.DefaultAmount, item.IsActive);

    public static FeeTypeResponse ToResponse(this FeeTypeValues feeType) =>
        new(
            feeType.Id,
            feeType.Name,
            feeType.Kind,
            feeType.Period,
            feeType.DefaultAmount,
            feeType.Description,
            feeType.DueDay,
            feeType.EarlyPaymentDays);

    public static FeeTypeOptionResponse ToResponse(this FeeTypeOption option) =>
        new(option.Id, option.Name, option.Kind, option.Period, option.DefaultAmount);

    public static FeeMemberOptionResponse ToResponse(this FeeMemberOption member) =>
        new(member.Id, member.MemberNumber, member.FullName);

    public static FeePaymentResponse ToResponse(this FeePaymentItem payment) =>
        new(
            payment.Id,
            payment.Amount,
            payment.PaidOn,
            payment.Method,
            payment.BankTransactionId,
            payment.Notes);

    public static FeeChargeResponse ToResponse(this FeeChargeItem charge) =>
        new(
            charge.Id,
            charge.MemberId,
            charge.MemberNumber,
            charge.MemberName,
            charge.FeeTypeName,
            charge.Concept,
            charge.PeriodStart,
            charge.PeriodEnd,
            charge.Amount,
            charge.DueDate,
            charge.CancelledAtUtc,
            charge.CancelReason,
            charge.Paid,
            charge.Pending,
            charge.Status,
            charge.Overdue,
            [.. charge.Payments.Select(ToResponse)],
            charge.Receipt?.ToResponse());

    public static FeePeriodRangeResponse ToResponse(this FeePeriodRange range) =>
        new(range.Start, range.End);

    // «Mis cuotas»: solo los campos que pinta la pantalla del socio.
    public static MyFeeChargeResponse ToMyResponse(this FeeChargeItem charge) =>
        new(
            charge.Id,
            charge.PeriodStart,
            charge.PeriodEnd,
            charge.Concept,
            charge.Amount,
            charge.DueDate,
            charge.Paid,
            charge.Pending,
            charge.Status,
            charge.Overdue,
            charge.Receipt?.ToResponse());

    public static ReceiptSummaryResponse ToResponse(this ReceiptInfo receipt) =>
        new(
            receipt.Id,
            receipt.Number,
            receipt.Status,
            receipt.IssuedAtUtc,
            receipt.CancelledAtUtc,
            receipt.CancelReason,
            receipt.IsManualCancellation);

    public static ReceiptResponse ToResponse(this ReceiptDetails receipt) =>
        new(
            receipt.Id,
            receipt.Number,
            receipt.FeeChargeId,
            receipt.MemberId,
            receipt.Status,
            receipt.IssuedAtUtc,
            receipt.CancelledAtUtc,
            receipt.CancelReason,
            receipt.IsManualCancellation,
            receipt.Culture,
            receipt.EntityName,
            receipt.EntityTaxId,
            receipt.MemberName,
            receipt.MemberNumber,
            receipt.MemberTaxId,
            receipt.Concept,
            receipt.PeriodStart,
            receipt.PeriodEnd,
            receipt.Amount,
            [.. receipt.Payments.Select(p => new ReceiptPaymentResponse(p.PaidOn, p.Method, p.Amount))]);
}
