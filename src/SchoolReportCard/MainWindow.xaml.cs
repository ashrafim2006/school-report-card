using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace SchoolReportCard;

public partial class MainWindow : Window
{
    private const string ProjectFilter = "پرونده کارنامه (*.reportcard)|*.reportcard";
    private const string AllClassesLabel = "همهٔ کلاس‌ها";
    private ReportProject? project;
    private string? projectPath;
    private string? savedSnapshot;
    private bool updatingFilter;

    public MainWindow()
    {
        InitializeComponent();
        TemplatePicker.ItemsSource = TemplateReport.Templates;
        TemplatePicker.SelectedIndex = 0;
    }

    private void DownloadWorkbook(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "فایل اکسل (*.xlsx)|*.xlsx", FileName = "نمونه نهایی اکسل پشتیبان.xlsx" };
        if (dialog.ShowDialog(this) != true) return;
        Run(() =>
        {
            using var input = TemplateReport.OpenAsset("Sample.xlsx");
            using var output = File.Create(dialog.FileName);
            input.CopyTo(output);
            StatusText.Text = "اکسل نمونه ذخیره شد.";
        });
    }

    private void OpenDemo(object sender, RoutedEventArgs e)
    {
        if (!CanReplaceProject()) return;
        ShowProject(CreateDemo(), null);
    }

    internal static ReportProject CreateDemo()
    {
        var demo = new ReportProject { WorkbookName = "نمونهٔ نمایشی • داده‌های ساختگی" };
        string[] titles = ["دین و زندگی", "فارسی", "عربی", "زبان انگلیسی", "حسابان", "هندسه", "فیزیک", "آمار و احتمال", "شیمی", "انسان و محیط زیست", "زمین‌شناسی", "تاریخ", "تربیت بدنی", "انضباط"];
        string[] students = ["آرمان نمونه", "پارسا نمایشی"];
        for (var index = 0; index < students.Length; index++)
            for (var lesson = 0; lesson < titles.Length; lesson++)
            {
                var conduct = lesson == titles.Length - 1;
                var score = (16 + (lesson + index) % 4).ToString();
                demo.Grades.Add(new GradeRow
                {
                    Sheet = "ریاضی", SourceRow = index + 2, Student = students[index], ClassName = "یازدهم ریاضی",
                    Subject = titles[lesson], Coefficient = "۲", IsConduct = conduct,
                    Continuous = conduct ? "" : "۱۸", Exam = conduct ? "" : score, Final = conduct ? "۲۰" : score,
                    GradeAverage = "۱۷٫۵", Level = conduct ? "" : "۲", OverallAverage = "۱۷٫۸۵",
                    OverallLevel = "۲", CohortAverage = "۱۷٫۵",
                    Metrics = conduct ? new() : new(){["رتبه"]=(index+2).ToString(),["تراز"]=(5200+lesson*15).ToString(),
                        ["میانگین مستمر"]="۱۷٫۵",["میانگین برگه"]="۱۶٫۵"},
                    Details = lesson==0 ? new(){["تعداد غیبت"]="۱",["زمان تاخیر"]="۱۰",["میزان ساعت مطالعه"]="۲۴"} : new()
                });
            }
        return demo;
    }

    private void ExportPdf(object sender, RoutedEventArgs e)
    {
        if (project is null || !CommitEdits()) return;
        var data = OutputSheet();
        if (data is null || data.Grades.Count == 0) return;

        var confirmed = Run(() =>
        {
            if (data.TemplateId is "dynamic" or "advisor" or "master")
            {
                var selected = GradesGrid.SelectedItem as GradeRow ?? data.Grades[0];
                var previewRows = data.TemplateId == "master"
                    ? data.Grades.ToArray()
                    : data.Grades.Where(r => r.Sheet == selected.Sheet && r.SourceRow == selected.SourceRow).ToArray();
                if (!ReportOptions.Preview(this, project, previewRows))
                    throw new OperationCanceledException();
                data.FontPoints = project.FontPoints;
                data.LessonFields = project.LessonFields;
                data.DetailFields = project.DetailFields;
                data.DecimalDisplay = project.DecimalDisplay;
                return;
            }

            var target = GradesGrid.SelectedItem as GradeRow ?? data.Grades[0];
            var rows = data.Grades.Where(row => row.Sheet == target.Sheet && row.SourceRow == target.SourceRow).ToArray();
            var preview = new ReportPreview(project, rows) { Owner = this };
            if (preview.ShowDialog() != true)
                throw new OperationCanceledException();

            project.FieldOffsets = preview.Draft.FieldOffsets;
            project.ReportFontFamily = preview.Draft.ReportFontFamily;
            project.BoldFinalGrades = preview.Draft.BoldFinalGrades;
            project.BoldStudentResults = preview.Draft.BoldStudentResults;
            project.FontPoints = preview.Draft.FontPoints;
            project.DecimalDisplay = preview.Draft.DecimalDisplay;

            data.FieldOffsets = project.FieldOffsets;
            data.ReportFontFamily = project.ReportFontFamily;
            data.BoldFinalGrades = project.BoldFinalGrades;
            data.BoldStudentResults = project.BoldStudentResults;
            data.FontPoints = project.FontPoints;
            data.DecimalDisplay = project.DecimalDisplay;
        });
        if (!confirmed) return;

        var dialog = new SaveFileDialog { Filter = "کارنامه PDF (*.pdf)|*.pdf", FileName = OutputName(data) + ".pdf" };
        if (dialog.ShowDialog(this) != true) return;
        Run(() =>
        {
            TemplateReport.Write(data, dialog.FileName);
            UpdateStatus("• PDF کارنامه ذخیره شد.");
            if (MessageBox.Show(this, "PDF را باز کنم؟", "کارنامه", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        });
    }

    private ReportProject? OutputSheet()
    {
        if(project==null || project.Grades.Count==0)return null;
        var name=ReportOptions.Sheet(this,project.Grades.Select(r=>r.Sheet).Distinct().ToArray());
        if(name==null)return null;
        var copy=project.CopySettings();
        copy.Grades=project.Grades.Where(r=>r.Sheet==name).ToList();
        return copy;
    }

    private static string OutputName(ReportProject data)=>string.Concat(("کارنامه-"+data.Grades[0].Sheet+"-"+TemplateReport.FindTemplate(data.TemplateId).Title)
        .Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));

    private void ChooseFields(object sender,RoutedEventArgs e)
    {
        if(project!=null && ReportOptions.Fields(this,project)) UpdateStatus("انتخاب فیلدها ذخیره شد.");
    }

    private void ImportWorkbook(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "فایل اکسل (*.xlsx)|*.xlsx" };
        if (dialog.ShowDialog(this) != true || !CanReplaceProject())
            return;

        Run(() => {
            string[] names;
            using(var workbook=new ClosedXML.Excel.XLWorkbook(dialog.FileName))
                names=workbook.Worksheets.Select(sheet=>sheet.Name).ToArray();
            var selected=ReportOptions.Sheet(this,names);
            if(selected!=null) ShowProject(WorkbookImport.ReadSheet(dialog.FileName,selected),null);
        });
    }

    private void OpenProject(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = ProjectFilter };
        if (dialog.ShowDialog(this) != true || !CanReplaceProject())
            return;

        Run(() => ShowProject(ReportProject.Open(dialog.FileName), dialog.FileName));
    }

    private void SaveProject(object sender, RoutedEventArgs e) => TrySave();

    private bool TrySave()
    {
        if (project is null || !CommitEdits())
            return false;

        var path = projectPath;
        if (path is null)
        {
            var dialog = new SaveFileDialog { Filter = ProjectFilter, DefaultExt = ".reportcard" };
            if (dialog.ShowDialog(this) != true)
                return false;
            path = dialog.FileName;
        }

        return Run(() =>
        {
            project.Save(path);
            projectPath = path;
            savedSnapshot = Snapshot();
            UpdateStatus("پروژه ذخیره شد.");
        });
    }

    private void TemplateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (project is null || TemplatePicker.SelectedValue is not string templateId)
            return;
        project.TemplateId = templateId;
        UpdateStatus();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = !CanReplaceProject();
        base.OnClosing(e);
    }

    private void ShowProject(ReportProject value, string? path)
    {
        project = value;
        projectPath = path;
        var templateId = path is null ? TemplatePicker.SelectedValue as string : value.TemplateId;
        value.TemplateId = TemplateReport.FindTemplate(templateId).Id;
        TemplatePicker.SelectedValue = value.TemplateId;
        savedSnapshot = path is null ? null : Snapshot();
        PopulateClassFilter(value);
        ApplyFilter();
        NotesList.ItemsSource = value.ImportNotes;
        NotesPanel.Visibility = value.ImportNotes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = ExportButton.IsEnabled = true;
        FieldsButton.IsEnabled = value.Grades.Count != 0;
        ClassFilter.IsEnabled = value.Grades.Count != 0;
        UpdateStatus();
    }

    private void PopulateClassFilter(ReportProject value)
    {
        updatingFilter = true;
        var classes = value.Grades.Select(g => g.ClassName)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct()
            .OrderBy(c => c)
            .Prepend(AllClassesLabel)
            .ToArray();
        ClassFilter.ItemsSource = classes;
        ClassFilter.SelectedIndex = 0;
        SearchBox.Text = "";
        updatingFilter = false;
    }

    private void FilterChanged(object sender, EventArgs e)
    {
        if (!updatingFilter) ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (project is null)
        {
            GradesGrid.ItemsSource = null;
            FilterCountText.Text = "بدون داده";
            return;
        }

        var query = SearchBox.Text.Trim();
        var selectedClass = ClassFilter.SelectedItem as string;
        var filtered = project.Grades.Where(r =>
            (string.IsNullOrEmpty(selectedClass) || selectedClass == AllClassesLabel || r.ClassName == selectedClass) &&
            (string.IsNullOrEmpty(query) ||
             r.Student.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
             r.Subject.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();

        GradesGrid.ItemsSource = filtered;
        var studentCount = filtered.Select(r => (r.Sheet, r.SourceRow)).Distinct().Count();
        FilterCountText.Text = $"نمایش {filtered.Count} ردیف ({studentCount} دانش‌آموز)";
    }

    private void UpdateStatus(string message = "")
    {
        if (project is null)
            return;

        var count = project.Grades.Select(row => (row.Sheet, row.SourceRow)).Distinct().Count();
        var template = TemplateReport.FindTemplate(project.TemplateId).Title;
        StatusText.Text = $"{project.WorkbookName} | {count} دانش‌آموز | قالب: {template} {message}";
    }

    private bool CommitEdits() => GradesGrid.CommitEdit(DataGridEditingUnit.Cell, true)
        && GradesGrid.CommitEdit(DataGridEditingUnit.Row, true);

    private string Snapshot() => System.Text.Json.JsonSerializer.Serialize(project);

    private bool CanReplaceProject()
    {
        if (project is null)
            return true;
        if (!CommitEdits())
            return false;
        if (Snapshot() == savedSnapshot)
            return true;

        var choice = MessageBox.Show(this, "تغییرات پروژه ذخیره شوند؟", "ذخیره پروژه",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return choice == MessageBoxResult.No || (choice == MessageBoxResult.Yes && TrySave());
    }

    private bool Run(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "عملیات انجام نشد", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }
}
