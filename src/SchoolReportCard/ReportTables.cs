using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SchoolReportCard;

internal static class ReportTables
{
    internal static readonly string[] Metrics = ["مستمر","برگه","نهایی","تراز","رتبه","سطح","ضریب","میانگین مستمر","میانگین برگه","میانگین نهایی"];
    internal static string[] Available(IEnumerable<GradeRow> rows) =>
        Metrics.Concat(rows.SelectMany(r => r.Metrics.Keys)).Distinct().ToArray();
    internal static string[] Selected(ReportProject p, string subject, IEnumerable<GradeRow> rows) =>
        p.SubjectFields.TryGetValue(subject, out var fields) ? fields.ToArray() : Available(rows);
    internal static string Value(GradeRow r, string field) => field switch
    {
        "مستمر" => r.Continuous, "برگه" => r.Exam, "نهایی" => r.IsConductGrade ? r.ConductScore : r.Final,
        "سطح" => r.Level, "ضریب" => r.Coefficient, "میانگین نهایی" => r.GradeAverage,
        _ => r.Metrics.GetValueOrDefault(field, "")
    };
    internal static Dictionary<string,string> Details(IEnumerable<GradeRow> rows)
    {
        var first = rows.First();
        var values = new Dictionary<string,string>();
        foreach (var row in rows)
            foreach (var item in row.Details) values.TryAdd(item.Key, item.Value);
        values.TryAdd("معدل دانش آموز",first.OverallAverage);
        values.TryAdd("سطح دانش آموز",first.OverallLevel);
        values.TryAdd("میانگین پایه",first.CohortAverage);
        return values;
    }

    private static string DetailValue(string field, string value, DecimalDisplay display) =>
        TemplateReport.FormatDecimal(value, display,
            allowSlash: field.StartsWith("معدل", StringComparison.Ordinal) || field.StartsWith("میانگین", StringComparison.Ordinal));

    internal static FlowDocument Document(ReportProject p, IReadOnlyList<GradeRow> rows)
    {
        var master = p.TemplateId == "master";
        var advisor = p.TemplateId == "advisor";
        var landscape = master || advisor;
        var paper = PaperSize(p.TemplateId);
        var width = paper.Width;
        var height = paper.Height;
        var doc = new FlowDocument { PageWidth=width, PageHeight=height, PagePadding=new Thickness(38),
            ColumnWidth=width, FlowDirection=FlowDirection.RightToLeft, FontFamily=TemplateReport.ReportFont(p.ReportFontFamily),
            FontSize=Math.Clamp(p.FontPoints,8,24)*96.0/72, TextAlignment=TextAlignment.Right };
        NumberSubstitution.SetSubstitution(doc, NumberSubstitutionMethod.European);
        var groups=rows.GroupBy(r => (r.Sheet,r.SourceRow)).Select(g=>g.ToArray()).ToArray();
        if (groups.Length==0) throw new InvalidDataException("داده‌ای برای گزارش وجود ندارد.");
        void Heading(string text, bool page=false, bool large=false)
        {
            doc.Blocks.Add(new Paragraph(new Run(TemplateReport.PrintableText(text))) { BreakPageBefore=page, KeepWithNext=true, FontWeight=FontWeights.Bold, TextAlignment=TextAlignment.Center,
                FontSize=doc.FontSize*(large?1.55:1.08), Foreground=Brushes.Teal, Margin=new Thickness(0,8,0,6) });
        }
        void Table(string[] headers, IEnumerable<string[]> data, string[]? bold=null)
        {
            var table=new Table { CellSpacing=0, Margin=new Thickness(0,0,0,10) };
            foreach(var _ in headers) table.Columns.Add(new TableColumn { Width=new GridLength(1,GridUnitType.Star) });
            var body=new TableRowGroup(); table.RowGroups.Add(body);
            void Row(string[] fields,bool header)
            {
                var row=new TableRow(); body.Rows.Add(row);
                for(int i=0;i<fields.Length;i++)
                    row.Cells.Add(new TableCell(new Paragraph(new Run(TemplateReport.PrintableText(fields[i]))) {Margin=new Thickness(0), TextAlignment=TextAlignment.Center}) {
                        Padding=new Thickness(4), BorderThickness=new Thickness(0.5), BorderBrush=Brushes.LightGray,
                        Background=header?Brushes.DarkSlateGray:Brushes.White, Foreground=header?Brushes.White:Brushes.Black,
                        FontWeight=header || bold?.Contains(headers[i])==true ? FontWeights.Bold:FontWeights.Normal });
            }
            Row(headers,true); foreach(var row in data) Row(row,false);
            doc.Blocks.Add(table);
        }
        if(master)
        {
            Heading("کارنامهٔ مادر  |  "+rows[0].Sheet,large:true);
            AddMasterTable(doc, p, groups);
            return doc;
        }
        for(int i=0;i<groups.Length;i++)
        {
            var group=groups[i]; var student=group[0];
            Heading(advisor?"پروندهٔ فردی مشاور":"کارنامهٔ تحصیلی",i>0,true);
            Heading($"{student.Student}   |   {student.ClassName}   |   {student.Sheet}");
            var metrics=group.SelectMany(r=>advisor?Available([r]):Selected(p,r.Subject,[r])).Distinct();
            foreach(var band in metrics.Chunk(landscape?7:4))
            {
                var included=group.Where(r=>advisor || Selected(p,r.Subject,[r]).Intersect(band).Any());
                Table(["درس",..band],included.Select(r=>new[]{r.Subject}.Concat(band.Select(k=>
                    advisor || Selected(p,r.Subject,[r]).Contains(k)
                        ?TemplateReport.FormatDecimal(Value(r,k),p.DecimalDisplay,allowSlash:true):"")).ToArray()),
                    p.BoldFinalGrades?["نهایی"]:null);
            }
            var details=Details(group).Where(pair=>advisor || p.DetailFields==null || p.DetailFields.Contains(pair.Key)).ToArray();
            if(details.Length>0)
            {
                Heading(advisor?"اطلاعات تکمیلی و شاخص‌های فردی":"خلاصهٔ فردی");
                Table(["شاخص","مقدار"],details.Select(d=>new[]{d.Key,DetailValue(d.Key,d.Value,p.DecimalDisplay)}),p.BoldStudentResults?["مقدار"]:null);
            }
        }
        return doc;
    }

    private static Size PaperSize(string template) => template switch
    {
        "master" => Millimeters(420, 297),
        "advisor" => Millimeters(297, 210),
        _ => Millimeters(210, 297)
    };

    private static Size Millimeters(double width, double height) => new(width * 96 / 25.4, height * 96 / 25.4);

    private static void AddMasterTable(FlowDocument doc, ReportProject project, GradeRow[][] students)
    {
        var courses = students.SelectMany(student => student).GroupBy(row => row.Subject)
            .Select(course => (Name: course.Key, Fields: Selected(project, course.Key, course)))
            .Where(course => course.Fields.Length > 0).ToArray();
        var details = students.Select(Details).ToArray();
        var detailFields = project.DetailFields?.ToArray() ?? details.SelectMany(item => item.Keys).Distinct().ToArray();
        string[] headings = ["دانش‌آموز", "کلاس", ..courses.SelectMany(course => course.Fields), ..detailFields];
        var table = new Table { CellSpacing = 0 };
        var data = new TableRowGroup();
        table.RowGroups.Add(data);

        // Keep all columns together. Very wide tables are scaled to the physical A3 page.
        var columnWidths = headings.Select((heading, index) => doc.FontSize *
            (index < 2 ? 10 : Math.Clamp(heading.Length * 0.39 + 1.6, 3.6, 10.0))).ToArray();
        var columnTotal = columnWidths.Sum();
        var horizontalPadding = doc.PagePadding.Left + doc.PagePadding.Right;
        var minimumWidth = columnTotal + horizontalPadding + 2;
        if (minimumWidth > doc.PageWidth)
        {
            doc.PageHeight *= minimumWidth / doc.PageWidth;
            doc.PageWidth = minimumWidth;
            doc.ColumnWidth = minimumWidth;
        }
        var fill = (doc.PageWidth - horizontalPadding - 2) / columnTotal;
        foreach (var column in columnWidths)
            table.Columns.Add(new TableColumn { Width = new GridLength(column * fill) });

        var sections = new TableRow();
        sections.Cells.Add(MasterCell("مشخصات", Brushes.DarkSlateGray, span: 2));
        foreach (var course in courses)
            sections.Cells.Add(MasterCell(course.Name, Brushes.DarkSlateGray, span: course.Fields.Length));
        if (detailFields.Length > 0)
            sections.Cells.Add(MasterCell("اطلاعات فردی", Brushes.DarkSlateGray, span: detailFields.Length));
        data.Rows.Add(sections);
        var headers = new TableRow();
        foreach (var heading in headings)
            headers.Cells.Add(MasterCell(heading, Brushes.Teal));
        data.Rows.Add(headers);
        for (var index = 0; index < students.Length; index++)
        {
            var student = students[index];
            var grades = student.ToLookup(row => row.Subject);
            var row = new TableRow();
            row.Cells.Add(MasterCell(student[0].Student));
            row.Cells.Add(MasterCell(student[0].ClassName));
            foreach (var course in courses)
            {
                var grade = grades[course.Name].FirstOrDefault();
                foreach (var field in course.Fields)
                    row.Cells.Add(MasterCell(grade is null ? "" : TemplateReport.FormatDecimal(Value(grade, field), project.DecimalDisplay, allowSlash: true),
                        bold: field == "نهایی" && project.BoldFinalGrades));
            }
            foreach (var field in detailFields)
                row.Cells.Add(MasterCell(DetailValue(field, details[index].GetValueOrDefault(field, ""), project.DecimalDisplay)));
            data.Rows.Add(row);
        }
        doc.Blocks.Add(table);
    }

    private static TableCell MasterCell(string content, Brush? header = null, int span = 1, bool bold = false) =>
        new(new Paragraph(new Run(TemplateReport.PrintableText(content))) { Margin = new Thickness(0), TextAlignment = TextAlignment.Center })
        {
            ColumnSpan = span, Padding = new Thickness(4), BorderThickness = new Thickness(0.55), BorderBrush = Brushes.LightGray,
            Background = header ?? Brushes.White, Foreground = header is null ? Brushes.Black : Brushes.White,
            FontWeight = bold || header is not null ? FontWeights.Bold : FontWeights.Normal
        };

    internal static void ExportPdf(ReportProject p,string path)
    {
        var doc=Document(p,p.Grades);
        var paper=PaperSize(p.TemplateId);
        var pages=((IDocumentPaginatorSource)doc).DocumentPaginator;
        pages.PageSize=new Size(doc.PageWidth,doc.PageHeight);
        pages.ComputePageCount();
        using var pdf=new PdfDocument();
        for(int i=0;i<pages.PageCount;i++)
        {
            using var source=pages.GetPage(i);
            var drawing=new DrawingVisual();
            using(var ctx=drawing.RenderOpen())
            {
                var bounds=new Rect(paper);
                ctx.DrawRectangle(Brushes.White,null,bounds);
                ctx.DrawRectangle(new VisualBrush(source.Visual){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(pages.PageSize),Stretch=Stretch.Fill},null,bounds);
            }
            var scale=p.TemplateId=="master"?3:2;
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(paper.Width*scale),(int)Math.Ceiling(paper.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var bytes=new MemoryStream(); encoder.Save(bytes); bytes.Position=0;
            using var image=XImage.FromStream(bytes);
            var page=pdf.AddPage(); page.Width=XUnit.FromPoint(paper.Width*0.75); page.Height=XUnit.FromPoint(paper.Height*0.75);
            using var graphics=XGraphics.FromPdfPage(page);
            graphics.DrawImage(image,0,0,page.Width.Point,page.Height.Point);
        }
        using var buffer=new MemoryStream(); pdf.Save(buffer,false); File.WriteAllBytes(path,buffer.ToArray());
    }
}
