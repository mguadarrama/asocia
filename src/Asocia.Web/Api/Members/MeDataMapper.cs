using Asocia.Core.Members;

namespace Asocia.Web.Api.Members;

// Traduccion de los records de Mis datos a los DTOs de la API.
internal static class MeDataMapper
{
    public static MeProfileResponse ToProfileResponse(
        MemberDataProfile profile, string? associationContactEmail) =>
        new(ToMemberResponse(profile), associationContactEmail);

    public static MyDataExportResponse ToResponse(MemberDataExport export) =>
        new(
            export.GeneratedAtUtc,
            ToMemberResponse(export.Member),
            [.. export.FeeCharges.Select(ToResponse)],
            [.. export.History.Select(h => new MyDataHistoryResponse(
                h.Kind, h.OccurredAtUtc, h.ByRoles, h.Details))],
            [.. export.Emails.Select(e => new MyDataEmailResponse(
                e.CreatedAtUtc, e.SentAtUtc, e.Subject, e.Status))]);

    private static MyDataMemberResponse ToMemberResponse(MemberDataProfile profile) =>
        new(
            profile.Id,
            profile.MemberNumber,
            profile.FirstName,
            profile.LastName,
            profile.Alias,
            profile.Email,
            profile.Phone,
            profile.NationalId,
            profile.CoHolderName,
            profile.Notes,
            profile.PreferredCulture,
            profile.JoinedOn,
            profile.LeftOn,
            profile.LeaveReason,
            profile.Roles,
            profile.LastLoginAtUtc,
            profile.IsSystemAccount,
            profile.RecurringFeeTypeName,
            profile.RecurringFeeAmount,
            profile.Capital is { } capital
                ? new MyDataCapitalResponse(
                    capital.Balance,
                    [.. capital.Entries.Select(entry => new MyDataCapitalEntryResponse(
                        entry.EntryDate, entry.Amount, entry.Concept))])
                : null);

    private static MyDataChargeResponse ToResponse(MemberDataCharge charge) =>
        new(
            charge.Id,
            charge.Concept,
            charge.FeeTypeName,
            charge.PeriodStart,
            charge.PeriodEnd,
            charge.Amount,
            charge.DueDate,
            charge.Status,
            charge.PendingAmount,
            charge.CancelledAtUtc,
            charge.CancelReason,
            [.. charge.Payments.Select(p => new MyDataPaymentResponse(
                p.Amount, p.PaidOn, p.Method, p.Notes))]);
}
