using System.Globalization;
using Asocia.Core.Fees;
using Asocia.Web.Resources.Fees;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Api.Fees;

// Compone el documento del PDF (etiquetas y valores ya traducidos y
// formateados en el idioma del recibo) para que el generador de
// Infrastructure solo tenga que maquetar.
internal static class ReceiptPresenter
{
    public static ReceiptDocumentInput Build(
        ReceiptDetails receipt, IStringLocalizer<FeesText> localizer)
    {
        var culture = CultureInfo.GetCultureInfo(
            receipt.Culture == "ca" ? "ca-ES" : "es-ES");

        string Text(string key) => localizer[key].Value;

        string Money(decimal amount) => amount.ToString("C", culture);

        static string Date(DateOnly date) =>
            date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        var rows = new List<ReceiptDocumentRow>
        {
            new(Text("Receipt_Pdf_Entity"), EntityValue(receipt)),
            new(Text("Receipt_Pdf_Member"), MemberValue(receipt)),
            new(Text("Receipt_Pdf_Concept"), receipt.Concept),
        };

        if (receipt.PeriodStart is { } periodStart)
        {
            rows.Add(new ReceiptDocumentRow(
                Text("Receipt_Pdf_Period"),
                PeriodText(periodStart, receipt.PeriodEnd ?? periodStart, culture)));
        }

        rows.Add(new ReceiptDocumentRow(Text("Receipt_Pdf_Amount"), Money(receipt.Amount)));

        string? banner = null;
        string? detail = null;
        if (receipt.Status == ReceiptStatus.Cancelled)
        {
            banner = Text("Receipt_Cancelled_Banner");
            var reason = receipt.CancelReason == ReceiptCancelReasons.PaymentRemoved
                ? Text("Receipt_Cancelled_PaymentRemoved")
                : receipt.CancelReason ?? "";
            var cancelledOn = receipt.CancelledAtUtc is { } at
                ? Date(DateOnly.FromDateTime(at))
                : "";
            detail = string.Format(
                CultureInfo.InvariantCulture,
                Text("Receipt_Cancelled_Detail"),
                cancelledOn,
                reason);
        }

        return new ReceiptDocumentInput(
            string.Format(CultureInfo.InvariantCulture, Text("Receipt_Title_Pdf"), receipt.Number),
            banner,
            detail,
            rows,
            Text("Details_Payments_Title"),
            Text("Charges_Column_Date"),
            Text("Charges_Column_Method"),
            Text("Charges_Column_Amount"),
            [.. receipt.Payments.Select(p => new ReceiptDocumentPayment(
                Date(p.PaidOn),
                Text($"Method_{p.Method}"),
                Money(p.Amount)))],
            Text("Receipt_Pdf_Total"),
            Money(receipt.Amount),
            Text("Receipt_Pdf_IssuedOn"),
            Date(DateOnly.FromDateTime(receipt.IssuedAtUtc)),
            Text("Receipt_Pdf_Footer"),
            receipt.LogoImage);
    }

    private static string EntityValue(ReceiptDetails receipt) =>
        receipt.EntityTaxId is { Length: > 0 } taxId
            ? $"{receipt.EntityName} ({taxId})"
            : receipt.EntityName;

    private static string MemberValue(ReceiptDetails receipt)
    {
        var value = receipt.MemberName;
        if (receipt.MemberNumber is { } number)
        {
            value += $" ({number})";
        }

        if (receipt.MemberTaxId is { Length: > 0 } taxId)
        {
            value += $" · {taxId}";
        }

        return value;
    }

    private static string PeriodText(DateOnly start, DateOnly end, CultureInfo culture)
    {
        // «marzo 2026» para un mes; el rango completo si abarca más.
        return start.Year == end.Year && start.Month == end.Month
            ? start.ToString("MMMM yyyy", culture)
            : string.Format(
                CultureInfo.InvariantCulture,
                "{0} – {1}",
                start.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                end.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
    }
}
