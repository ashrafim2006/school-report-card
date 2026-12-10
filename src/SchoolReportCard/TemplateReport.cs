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
    internal const int LayoutWidth = 993;
    internal const int LayoutHeight = 1404;

    internal sealed record BuiltInTemplate(string Id, string Title, string AssetName);
    internal sealed record LayoutField(string Id, string Title, double X, double Y, double Width, double Size = 20);

    internal static IReadOnlyList<LayoutField> Fields { get; } =
    [
        new("student", "نام دانش‌آموز", 600, 190, 280, 23),
        new("subject", "ستون نام درس", 836, 349, 142),
        new("coefficient", "ستون ضریب", 720, 349, 45),
        new("continuous", "ستون مستمر", 629, 349, 100),
        new("exam", "ستون پایانی", 505, 349, 100),
        new("final", "ستون نمرهٔ کلی", 354, 349, 125),
        new("grade-average", "ستون میانگین پایه", 202, 349, 100),
        new("level", "ستون سطح", 106, 349, 45),
        new("conduct", "نمرهٔ انضباط", 480, 1178, 125),
        new("overall", "معدل کل", 494, 1316, 125),
        new("overall-level", "سطح دانش‌آموز", 367, 1318, 39),
        new("cohort", "میانگین پایه در پایین صفحه", 224, 1320, 125)
    ];

    private static readonly IReadOnlyDictionary<string, LayoutField> FieldMap = Fields.ToDictionary(field => field.Id);

    internal static IReadOnlyList<BuiltInTemplate> Templates { get; } =
        [new("template-1", "قالب شمارهٔ ۱ · یازدهم ریاضی", "Template.pdf"),
         new("dynamic", "کارنامهٔ پویا", ""), new("advisor", "کارنامهٔ فردی مشاور", ""), new("master", "کارنامهٔ مادر", "")];

    internal static BuiltInTemplate FindTemplate(string? id) =>
        Templates.FirstOrDefault(template => template.Id == id) ?? Templates[0];

    internal static IReadOnlyList<string> FontFamilies { get; } = Fonts.SystemFontFamilies
        .Select(font => font.Source).Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToArray();

    internal static string ResolveFont(string? requested) =>
        FontFamilies.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase)) ?? "Tahoma";

    internal static FontFamily ReportFont(string? requested) =>
        new($"{ResolveFont(requested)}, Tahoma, Segoe UI, Global User Interface");

    // Use glyphs supported by Persian report fonts for the ezafe and decimal point.
    internal static string PrintableText(string value) =>
        value.Replace("ه\u0654", "ه\u200cی", StringComparison.Ordinal)
            .Replace("ۀ", "ه\u200cی", StringComparison.Ordinal)
            .Replace('\u066b', '.');

    private static readonly System.Text.RegularExpressions.Regex DecimalNumber =
        new(@"^\s*[+\-\u2212]?\p{Nd}+(?:[.\u066b/]\p{Nd}+|[,\u060c]\p{Nd}{1,2})?\s*$");

    private static readonly NumberSubstitution KeepSeparators =
        new(NumberCultureSource.Text, null, NumberSubstitutionMethod.European);

    internal static string FormatDecimal(string value, DecimalDisplay display, bool allowSlash = false)
    {
        var separator = display == DecimalDisplay.Slash ? '/' : '.';
        if ((!allowSlash && value.Contains('/')) || !DecimalNumber.IsMatch(value))
            return value.Replace('\u066b', separator);

        var formatted = value.Replace('\u066b', separator).Replace('.', separator).Replace(',', separator)
            .Replace('\u060c', separator).Replace('/', separator);
        return string.Create(formatted.Length, formatted, (target, source) =>
        {
            for (var index = 0; index < source.Length; index++)
                target[index] = source[index] switch
                {
                    >= '0' and <= '9' => (char)('۰' + source[index] - '0'),
                    >= '٠' and <= '٩' => (char)('۰' + source[index] - '٠'),
                    var symbol => symbol
                };
        });
    }

    public static Stream OpenAsset(string name) => typeof(TemplateReport).Assembly
        .GetManifestResourceStream($"SchoolReportCard.{name}") ?? throw new InvalidDataException(name);

    public static void Write(ReportProject project, string destination)
    {
        if (project.TemplateId is "dynamic" or "advisor" or "master")
        {
            ReportTables.ExportPdf(project, destination);
            return;
        }
        using var asset = OpenAsset(FindTemplate(project.TemplateId).AssetName);
        using var template = PdfReader.Open(asset, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        foreach (var group in project.Grades.GroupBy(row => (row.Sheet, row.SourceRow)))
        {
            var page = output.AddPage(template.Pages[0]);
            using var overlay = new MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(RenderStudent(project, group.ToArray())));
            encoder.Save(overlay);
            overlay.Position = 0;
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

    internal static BitmapSource RenderStudent(ReportProject project, IReadOnlyList<GradeRow> rows)
    {
        var student = rows.First();
        var regular = rows.Where(row => !row.IsConductGrade).ToArray();
        var conduct = rows.Where(row => row.IsConductGrade && row.ConductScore.Length != 0).ToArray();
        if (regular.Length > 13 || conduct.Length > 1)
            throw new InvalidDataException($"تعداد درس‌های «{student.Student}» از ظرفیت قالب بیشتر است.");

        var font = ReportFont(project.ReportFontFamily);
        var normal = new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var bold = new Typeface(font, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            void Paint(string id, string value, double vertical = 0, bool heavy = false)
            {
                var field = FieldMap[id];
                var offset = project.FieldOffsets.GetValueOrDefault(id);
                var text = id is "student" or "subject" ? value : FormatDecimal(value, project.DecimalDisplay, allowSlash: true);
                WriteText(context, heavy ? bold : normal, text, field.X + (offset?.X ?? 0),
                    field.Y + vertical + (offset?.Y ?? 0), field.Width, field.Size * Math.Clamp(project.FontPoints,8,24)/12.0);
            }

            void PaintRow(GradeRow row, double dy, bool isConduct)
            {
                Paint("subject", row.Subject, dy);
                Paint("coefficient", row.Coefficient, dy);
                Paint("grade-average", row.GradeAverage, dy);
                Paint("level", row.Level, dy);
                if (isConduct)
                    Paint("conduct", row.ConductScore, heavy: project.BoldFinalGrades);
                else
                {
                    Paint("final", row.Final, dy, project.BoldFinalGrades);
                    Paint("continuous", row.Continuous, dy);
                    Paint("exam", row.Exam, dy);
                }
            }

            Paint("student", student.Student);
            for (var index = 0; index < regular.Length; index++)
                PaintRow(regular[index], index * 63.8, false);

            if (conduct.Length == 1)
                PaintRow(conduct[0], 1178 - 349, true);

            Paint("overall", student.OverallAverage, heavy: project.BoldStudentResults);
            Paint("overall-level", student.OverallLevel, heavy: project.BoldStudentResults);
            Paint("cohort", student.CohortAverage);
        }

        var bitmap = new RenderTargetBitmap(LayoutWidth * 2, LayoutHeight * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    private static void WriteText(DrawingContext context, Typeface typeface, string value, double x, double y, double width, double size = 20)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        value = PrintableText(value);
        var culture = CultureInfo.GetCultureInfo("fa-IR");
        var text = new FormattedText(value, culture, FlowDirection.RightToLeft, typeface, size, Brushes.Black,
            KeepSeparators, TextFormattingMode.Ideal, 2);
        if (text.Width > width)
            text = new FormattedText(value, culture, FlowDirection.RightToLeft, typeface,
                Math.Max(12, size * width / text.Width * 0.96), Brushes.Black, KeepSeparators, TextFormattingMode.Ideal, 2);
        text.TextAlignment = TextAlignment.Center;
        text.MaxTextWidth = width;
        text.MaxLineCount = 2;
        text.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(text, new Point(x - width / 2, y - text.Height / 2));
    }
}
