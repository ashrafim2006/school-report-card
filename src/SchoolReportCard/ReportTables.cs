using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClosedXML.Excel;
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

    internal static FlowDocument Document(ReportProject p, IReadOnlyList<GradeRow> rows)
    {
        var master = p.TemplateId == "master";
        var advisor = p.TemplateId == "advisor";
        var landscape = master || advisor;
        var width = (landscape ? 297 : 210) * 96 / 25.4;
        var height = (landscape ? 210 : 297) * 96 / 25.4;
        var doc = new FlowDocument { PageWidth=width, PageHeight=height, PagePadding=new Thickness(38),
            ColumnWidth=width, FlowDirection=FlowDirection.RightToLeft, FontFamily=new FontFamily(TemplateReport.ResolveFont(p.ReportFontFamily)),
            FontSize=Math.Clamp(p.FontPoints,8,24)*96.0/72, TextAlignment=TextAlignment.Right };
        var groups=rows.GroupBy(r => (r.Sheet,r.SourceRow)).Select(g=>g.ToArray()).ToArray();
        if (groups.Length==0) throw new InvalidDataException("داده‌ای برای گزارش وجود ندارد.");
        void Heading(string text, bool page=false, bool large=false)
        {
            doc.Blocks.Add(new Paragraph(new Run(text)) { BreakPageBefore=page, KeepWithNext=true, FontWeight=FontWeights.Bold, TextAlignment=TextAlignment.Center,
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
                    row.Cells.Add(new TableCell(new Paragraph(new Run(fields[i])) {Margin=new Thickness(0), TextAlignment=TextAlignment.Center}) {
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
            foreach(var subject in rows.GroupBy(r=>r.Subject))
                foreach(var band in Selected(p,subject.Key,subject).Chunk(6))
                {
                    Heading(subject.Key);
                    Table(["دانش‌آموز","کلاس",..band], groups.Select(g=>{
                        var r=g.FirstOrDefault(x=>x.Subject==subject.Key);
                        return new[]{g[0].Student,g[0].ClassName}.Concat(band.Select(k=>r==null?"":Value(r,k))).ToArray(); }));
                }
            var allDetails=groups.Select(g=>Details(g)).ToArray();
            foreach(var band in (p.DetailFields?.AsEnumerable() ?? allDetails.SelectMany(d=>d.Keys).Distinct()).Chunk(5))
            {
                Heading("اطلاعات فردی");
                Table(["دانش‌آموز",..band],groups.Select((g,i)=>new[]{g[0].Student}.Concat(band.Select(k=>allDetails[i].GetValueOrDefault(k,""))).ToArray()));
            }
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
                    advisor || Selected(p,r.Subject,[r]).Contains(k)?Value(r,k):"")).ToArray()),
                    p.BoldFinalGrades?["نهایی"]:null);
            }
            var details=Details(group).Where(pair=>advisor || p.DetailFields==null || p.DetailFields.Contains(pair.Key)).ToArray();
            if(details.Length>0)
            {
                Heading(advisor?"اطلاعات تکمیلی و شاخص‌های فردی":"خلاصهٔ فردی");
                Table(["شاخص","مقدار"],details.Select(d=>new[]{d.Key,d.Value}),p.BoldStudentResults?["مقدار"]:null);
            }
        }
        return doc;
    }

    internal static void ExportPdf(ReportProject p,string path)
    {
        var doc=Document(p,p.Grades);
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
                var bounds=new Rect(pages.PageSize);
                ctx.DrawRectangle(Brushes.White,null,bounds);
                ctx.DrawRectangle(new VisualBrush(source.Visual){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds,Stretch=Stretch.Fill},null,bounds);
            }
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(doc.PageWidth*2),(int)Math.Ceiling(doc.PageHeight*2),192,192,PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var bytes=new MemoryStream(); encoder.Save(bytes); bytes.Position=0;
            using var image=XImage.FromStream(bytes);
            var page=pdf.AddPage(); page.Width=XUnit.FromPoint(doc.PageWidth*0.75); page.Height=XUnit.FromPoint(doc.PageHeight*0.75);
            using var graphics=XGraphics.FromPdfPage(page);
            graphics.DrawImage(image,0,0,page.Width.Point,page.Height.Point);
        }
        using var buffer=new MemoryStream(); pdf.Save(buffer,false); File.WriteAllBytes(path,buffer.ToArray());
    }

    internal static void MasterWorkbook(ReportProject p,string path)
    {
        using var book=new XLWorkbook();
        foreach(var sheet in p.Grades.GroupBy(r=>r.Sheet))
        {
            var ws=book.Worksheets.Add(sheet.Key);
            ws.RightToLeft=true;
            var students=sheet.GroupBy(r=>r.SourceRow).Select(g=>g.ToArray()).ToArray();
            int col=1;
            void Column(string title,Func<GradeRow[],string> get,bool numeric=false)
            {
                ws.Cell(2,col).Value=title;
                for(int i=0;i<students.Length;i++){
                    var value=get(students[i]);
                    if(numeric && double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var number))
                        ws.Cell(i+3,col).Value=number;
                    else ws.Cell(i+3,col).Value=value;
                }
                col++;
            }
            void Group(int start,string title){
                if(col<=start)return;
                if(col-start>1)ws.Range(1,start,1,col-1).Merge();
                ws.Cell(1,start).Value=title;
            }
            Column("نام و نام خانوادگی",g=>g[0].Student); Column("کلاس",g=>g[0].ClassName); Group(1,"مشخصات");
            foreach(var subject in sheet.GroupBy(r=>r.Subject)){
                var start=col;
                foreach(var k in Selected(p,subject.Key,subject))
                    Column(k,g=>g.FirstOrDefault(r=>r.Subject==subject.Key) is {} r?Value(r,k):"",true);
                Group(start,subject.Key);
            }
            var extras=students.ToDictionary(g=>g[0].SourceRow,g=>Details(g));
            var begin=col;
            foreach(var k in p.DetailFields?.AsEnumerable() ?? extras.Values.SelectMany(d=>d.Keys).Distinct())
                Column(k,g=>extras[g[0].SourceRow].GetValueOrDefault(k,""));
            Group(begin,"اطلاعات تکمیلی");
            ws.Range(1,1,2,col-1).Style.Fill.BackgroundColor=XLColor.DarkSlateGray;
            ws.Range(1,1,students.Length+2,col-1).Style.Font.FontName=TemplateReport.ResolveFont(p.ReportFontFamily);
            ws.Range(1,1,students.Length+2,col-1).Style.Font.FontSize=Math.Clamp(p.FontPoints,8,24);
            ws.Range(1,1,2,col-1).Style.Font.FontColor=XLColor.White;
            ws.Range(1,1,2,col-1).Style.Font.Bold=true;
            ws.Columns(1,col-1).Width=19; ws.Column(1).Width=28;
            ws.SheetView.Freeze(2,2);
            ws.PageSetup.PaperSize=XLPaperSize.A3Paper; ws.PageSetup.PageOrientation=XLPageOrientation.Landscape;
            ws.PageSetup.SetRowsToRepeatAtTop(1,2); ws.PageSetup.SetColumnsToRepeatAtLeft(1,2);
        }
        book.SaveAs(path);
    }
}
