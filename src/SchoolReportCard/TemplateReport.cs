using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace SchoolReportCard;

internal static class TemplateReport
{
    private const int LayoutWidth = 993;
    private const int LayoutHeight = 1404;

    internal sealed record BuiltInTemplate(string Id, string Title, string AssetName);

    internal static IReadOnlyList<BuiltInTemplate> Templates { get; } =
        [new("template-1", "قالب شمارهٔ ۱ · یازدهم ریاضی", "Template.pdf")];

    internal static BuiltInTemplate FindTemplate(string? id) =>
        Templates.FirstOrDefault(template => template.Id == id) ?? Templates[0];

    internal static IReadOnlyList<string> FontFamilies { get; } = Fonts.SystemFontFamilies
        .Select(font => font.Source).Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();

    internal static string ResolveFont(string? requested) =>
        FontFamilies.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase)) ?? "Tahoma";

    public static Stream OpenAsset(string name) => typeof(TemplateReport).Assembly
        .GetManifestResourceStream($"SchoolReportCard.{name}") ?? throw new InvalidDataException(name);

    public static void Write(ReportProject project, string destination)
    {
        using var asset = OpenAsset(FindTemplate(project.TemplateId).AssetName);
        using var template = PdfReader.Open(asset, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        var font = new FontFamily(ResolveFont(project.ReportFontFamily));
        var regularFont = new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var boldFont = new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var finalFont = project.BoldFinalGrades ? boldFont : regularFont;
        var resultFont = project.BoldStudentResults ? boldFont : regularFont;
        foreach (var group in project.Grades.GroupBy(row => (row.Sheet, row.SourceRow)))
        {
            var regular = group.Where(row => !row.IsConductGrade).ToArray();
            var conduct = group.Where(row => row.IsConductGrade && row.ConductScore.Length != 0).ToArray();
            if (regular.Length > 13 || conduct.Length > 1)
                throw new InvalidDataException($"تعداد درس‌های «{group.First().Student}» از ظرفیت قالب بیشتر است.");

            var page = output.AddPage(template.Pages[0]);
            using var overlay = Draw(group.First(), regular, conduct.SingleOrDefault(), regularFont, finalFont, resultFont);
            using var image = XImage.FromStream(overlay);
            using var canvas = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
            canvas.DrawImage(image, 0, 0, page.Width.Point, page.Height.Point);
        }

        if (output.PageCount == 0)
            throw new InvalidDataException("برای ساخت PDF ابتدا داده‌های دانش‌آموزان را وارد کنید.");

        using var file = new MemoryStream();
        output.Save(file, false);
        File.WriteAllBytes(destination, file.ToArray());
    }

    private static MemoryStream Draw(GradeRow student, GradeRow[] regular, GradeRow? conduct,
        Typeface regularFont, Typeface finalFont, Typeface resultFont)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            WriteText(context, regularFont, student.Student, 600, 190, 280, 23);
            for (var index = 0; index < regular.Length; index++)
                DrawRow(context, regularFont, finalFont, regular[index], 349 + index * 63.8, false);

            if (conduct is not null)
                DrawRow(context, regularFont, finalFont, conduct, 1178, true);

            WriteText(context, resultFont, student.OverallAverage, 494, 1316, 125);
            WriteText(context, resultFont, student.OverallLevel, 367, 1318, 39);
            WriteText(context, regularFont, student.CohortAverage, 224, 1320, 125);
        }

        var bitmap = new RenderTargetBitmap(LayoutWidth * 2, LayoutHeight * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        return stream;
    }

    private static void DrawRow(DrawingContext context, Typeface regular, Typeface final, GradeRow row, double y, bool conduct)
    {
        WriteText(context, regular, row.Subject, 836, y, 142);
        WriteText(context, regular, row.Coefficient, 720, y, 45);
        WriteText(context, final, conduct ? row.ConductScore : row.Final, conduct ? 480 : 354, y, 125);
        WriteText(context, regular, row.GradeAverage, 202, y, 100);
        WriteText(context, regular, row.Level, 106, y, 45);
        if (conduct) return;
        WriteText(context, regular, row.Continuous, 629, y, 100);
        WriteText(context, regular, row.Exam, 505, y, 100);
    }

    private static void WriteText(DrawingContext context, Typeface typeface, string value, double x, double y, double width, double size = 20)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var culture = CultureInfo.GetCultureInfo("fa-IR");
        var text = new FormattedText(value, culture, FlowDirection.RightToLeft, typeface, size, Brushes.Black, 2);
        if (text.Width > width)
            text = new FormattedText(value, culture, FlowDirection.RightToLeft, typeface,
                Math.Max(12, size * width / text.Width * 0.96), Brushes.Black, 2);
        text.TextAlignment = TextAlignment.Center;
        text.MaxTextWidth = width;
        text.MaxLineCount = 2;
        text.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(text, new Point(x - width / 2, y - text.Height / 2));
    }
}
