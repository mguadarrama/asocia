using Asocia.Core.Home;

namespace Asocia.Web.Api.Home;

// Resumen de la página de Inicio. Los bloques que la sesión no puede ver
// llegan como null (no se rellenan en el servidor). Los nombres de los DTO
// son el contrato: el cliente TypeScript se genera a partir de ellos.
public sealed record HomeSummaryResponse(
    HomeMemberSummaryResponse? Member,
    HomeTreasurySummaryResponse? Treasury,
    HomeSecretarySummaryResponse? Secretary,
    HomeAccountsSummaryResponse? Accounts,
    HomeAdminSummaryResponse? Admin);

public sealed record HomeMemberSummaryResponse(int PendingCount, decimal PendingAmount);

public sealed record HomeTreasurySummaryResponse(
    int IncomesToReview,
    int UnclassifiedMovements,
    int OverdueCharges,
    decimal OverdueAmount,
    DateTime? LastImportAtUtc);

public sealed record HomeSecretarySummaryResponse(
    int JoinedLast30Days,
    int LeftLast30Days,
    int ActiveWithoutEmail,
    int FailedInvitations,
    int PendingAnonymizations);

public sealed record HomeAccountsSummaryResponse(
    decimal BankBalance,
    decimal CashBalance,
    decimal PendingToCollect);

public sealed record HomeAdminSummaryResponse(int FailedEmails, int PendingEmails);

internal static class HomeSummaryMapper
{
    public static HomeSummaryResponse ToResponse(HomeSummary summary) =>
        new(
            summary.Member is null
                ? null
                : new HomeMemberSummaryResponse(
                    summary.Member.PendingCount, summary.Member.PendingAmount),
            summary.Treasury is null
                ? null
                : new HomeTreasurySummaryResponse(
                    summary.Treasury.IncomesToReview,
                    summary.Treasury.UnclassifiedMovements,
                    summary.Treasury.OverdueCharges,
                    summary.Treasury.OverdueAmount,
                    summary.Treasury.LastImportAtUtc),
            summary.Secretary is null
                ? null
                : new HomeSecretarySummaryResponse(
                    summary.Secretary.JoinedLast30Days,
                    summary.Secretary.LeftLast30Days,
                    summary.Secretary.ActiveWithoutEmail,
                    summary.Secretary.FailedInvitations,
                    summary.Secretary.PendingAnonymizations),
            summary.Accounts is null
                ? null
                : new HomeAccountsSummaryResponse(
                    summary.Accounts.BankBalance,
                    summary.Accounts.CashBalance,
                    summary.Accounts.PendingToCollect),
            summary.Admin is null
                ? null
                : new HomeAdminSummaryResponse(
                    summary.Admin.FailedEmails, summary.Admin.PendingEmails));
}
