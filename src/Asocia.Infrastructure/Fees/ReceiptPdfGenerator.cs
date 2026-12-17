using System.Reflection;
using Asocia.Core.Fees;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using PdfSharp.Drawing;
using Unit = MigraDoc.DocumentObjectModel.Unit;

namespace Asocia.Infrastructure.Fees;

// Genera el PDF del recibo en el servidor (A4 con MigraDoc). Las
// fuentes van embebidas en el ensamblado (Liberation Sans, SIL OFL 1.1;
// ver Fees/Fonts) porque la imagen Docker no trae fuentes del sistema:
// sin esto, MigraDoc no encontraría ninguna en Linux.
public sealed class ReceiptPdfGenerator : IReceiptPdfGenerator
{
    private const string FontFamily = "AsociaSans";

    public byte[] Generate(ReceiptDocumentInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        EmbeddedFonts.EnsureRegistered();

        var document = BuildDocument(input);

        string? logoPath = null;
        try
        {
            var section = document.Sections[0];
            if (input.LogoImage is { Length: > 0 })
            {
                logoPath = WriteLogoTempFile(input.LogoImage);
                var logo = section.AddImage(logoPath);
                logo.Width = Unit.FromCentimeter(4);
                logo.LockAspectRatio = true;
            }
            // El resto del contenido va tras el logo: se construye aquí
            // para que el fichero temporal exista durante la maquetación.
            AddBody(section, input);

            using var stream = new MemoryStream();
            var renderer = new PdfDocumentRenderer { Document = document };
            renderer.RenderDocument();
            renderer.PdfDocument!.Save(stream, false);
            return stream.ToArray();
        }
        finally
        {
            if (logoPath is not null && File.Exists(logoPath))
            {
                File.Delete(logoPath);
            }
        }
    }

    private static Document BuildDocument(ReceiptDocumentInput input)
    {
        var document = new Document();
        var normal = document.Styles["Normal"]!;
        normal.Font.Name = FontFamily;
        normal.Font.Size = 11;
        normal.ParagraphFormat.SpaceAfter = 4;

        var title = document.Styles.AddStyle("ReceiptTitle", "Normal");
        title.Font.Size = 20;
        title.Font.Bold = true;
        title.ParagraphFormat.SpaceAfter = 10;

        var banner = document.Styles.AddStyle("ReceiptBanner", "Normal");
        banner.Font.Size = 16;
        banner.Font.Bold = true;
        banner.Font.Color = new Color(0xC0, 0x27, 0x2D);
        banner.ParagraphFormat.SpaceAfter = 2;

        var heading = document.Styles.AddStyle("ReceiptHeading", "Normal");
        heading.Font.Size = 13;
        heading.Font.Bold = true;
        heading.ParagraphFormat.SpaceBefore = 12;
        heading.ParagraphFormat.SpaceAfter = 6;

        var label = document.Styles.AddStyle("ReceiptLabel", "Normal");
        label.Font.Bold = true;

        var total = document.Styles.AddStyle("ReceiptTotal", "Normal");
        total.Font.Size = 13;
        total.Font.Bold = true;
        total.ParagraphFormat.SpaceBefore = 10;

        var footer = document.Styles.AddStyle("ReceiptFooter", "Normal");
        footer.Font.Size = 9;
        footer.Font.Italic = true;
        footer.Font.Color = new Color(0x5A, 0x5A, 0x5A);
        footer.ParagraphFormat.SpaceBefore = 16;

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromCentimeter(2);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(2);
        section.PageSetup.LeftMargin = Unit.FromCentimeter(2);
        section.PageSetup.RightMargin = Unit.FromCentimeter(2);
        return document;
    }

    private static void AddBody(Section section, ReceiptDocumentInput input)
    {
        var title = section.AddParagraph(input.Title);
        title.Style = "ReceiptTitle";

        if (input.CancelledBanner is not null)
        {
            var banner = section.AddParagraph(input.CancelledBanner);
            banner.Style = "ReceiptBanner";
            if (!string.IsNullOrWhiteSpace(input.CancelledDetail))
            {
                section.AddParagraph(input.CancelledDetail);
            }
        }

        var rows = section.AddTable();
        rows.AddColumn(Unit.FromCentimeter(4.5));
        rows.AddColumn(Unit.FromCentimeter(12.5));
        rows.Style = "Normal";
        foreach (var row in input.Rows)
        {
            var cells = rows.AddRow().Cells;
            var label = cells[0].AddParagraph(row.Label);
            label.Style = "ReceiptLabel";
            cells[1].AddParagraph(row.Value);
        }

        var paymentsTitle = section.AddParagraph(input.PaymentsTitle);
        paymentsTitle.Style = "ReceiptHeading";

        var payments = section.AddTable();
        payments.AddColumn(Unit.FromCentimeter(4));
        payments.AddColumn(Unit.FromCentimeter(8));
        payments.AddColumn(Unit.FromCentimeter(5));
        payments.Style = "Normal";

        var header = payments.AddRow().Cells;
        var headerLabel = header[0].AddParagraph(input.ColumnDate);
        headerLabel.Style = "ReceiptLabel";
        var headerMethod = header[1].AddParagraph(input.ColumnMethod);
        headerMethod.Style = "ReceiptLabel";
        var headerAmount = header[2].AddParagraph(input.ColumnAmount);
        headerAmount.Style = "ReceiptLabel";
        headerAmount.Format.Alignment = ParagraphAlignment.Right;

        foreach (var payment in input.Payments)
        {
            var cells = payments.AddRow().Cells;
            cells[0].AddParagraph(payment.Date);
            cells[1].AddParagraph(payment.Method);
            var amount = cells[2].AddParagraph(payment.Amount);
            amount.Format.Alignment = ParagraphAlignment.Right;
        }

        var total = section.AddParagraph($"{input.TotalLabel} {input.TotalValue}");
        total.Style = "ReceiptTotal";

        section.AddParagraph($"{input.IssuedLabel} {input.IssuedValue}");

        var footer = section.AddParagraph(input.Footer);
        footer.Style = "ReceiptFooter";
    }

    // MigraDoc lee las imágenes de un fichero: se deja el logo en un
    // temporal con nombre único (varias descargas a la vez) y se borra
    // al terminar. PNG o JPEG, según la firma.
    private static string WriteLogoTempFile(byte[] image)
    {
        var isPng = image.Length >= 2 && image[0] == 0x89 && image[1] == 0x50;
        var path = Path.Combine(
            Path.GetTempPath(), $"asocia-logo-{Guid.NewGuid():N}{(isPng ? ".png" : ".jpg")}");
        File.WriteAllBytes(path, image);
        return path;
    }
}

// Fuentes embebidas: un solo registro global (PDFsharp no admite
// resolver por documento) y los bytes se leen del propio ensamblado.
internal static class EmbeddedFonts
{
    internal const string RegularFace = "AsociaSans#Regular";
    internal const string BoldFace = "AsociaSans#Bold";
    internal const string ItalicFace = "AsociaSans#Italic";
    internal const string BoldItalicFace = "AsociaSans#BoldItalic";

    private static readonly object Gate = new();
    private static readonly Dictionary<string, byte[]> Cache = new(StringComparer.Ordinal);

    public static void EnsureRegistered()
    {
        lock (Gate)
        {
            // PDFsharp 6.5 va bajo AGPL-3.0 (la misma licencia que Asocia)
            // y exige declararlo en código la primera vez.
            PdfSharp.PdfSharpLicense.SetAgplLicense();
            GlobalFontSettings.FontResolver ??= new Resolver();
        }
    }

    private static byte[] Load(string faceName)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(faceName, out var bytes))
            {
                return bytes;
            }

            var resource = faceName switch
            {
                BoldFace => "Asocia.Fonts.LiberationSans-Bold.ttf",
                ItalicFace => "Asocia.Fonts.LiberationSans-Italic.ttf",
                BoldItalicFace => "Asocia.Fonts.LiberationSans-BoldItalic.ttf",
                _ => "Asocia.Fonts.LiberationSans-Regular.ttf",
            };

            using var stream = typeof(EmbeddedFonts).Assembly
                .GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Falta la fuente embebida {resource}.");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            bytes = memory.ToArray();
            Cache[faceName] = bytes;
            return bytes;
        }
    }

    private sealed class Resolver : IFontResolver
    {
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
            new((bold, italic) switch
            {
                (true, true) => BoldItalicFace,
                (true, false) => BoldFace,
                (false, true) => ItalicFace,
                _ => RegularFace,
            });

        public byte[] GetFont(string faceName) => Load(faceName);
    }
}
