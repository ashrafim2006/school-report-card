using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace SchoolReportCard;

public partial class MainWindow : Window
{
    private const string ProjectFilter = "پرونده کارنامه (*.reportcard)|*.reportcard";
    private ReportProject? project;
    private string? projectPath;
    private string? savedSnapshot;

    public MainWindow() => InitializeComponent();

    private void ImportWorkbook(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "فایل اکسل (*.xlsx)|*.xlsx" };
        if (dialog.ShowDialog(this) != true || !CanReplaceProject())
            return;

        Run(() => ShowProject(WorkbookImport.Read(dialog.FileName), null));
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

    private void SelectTemplate(object sender, RoutedEventArgs e)
    {
        if (project is null)
            return;

        var dialog = new OpenFileDialog { Filter = "قالب PDF (*.pdf)|*.pdf" };
        if (dialog.ShowDialog(this) != true)
            return;

        Run(() =>
        {
            var bytes = File.ReadAllBytes(dialog.FileName);
            if (!bytes.AsSpan().StartsWith("%PDF-"u8))
                throw new InvalidDataException("فایل انتخاب‌شده PDF معتبر نیست.");
            project.TemplatePdf = bytes;
            project.TemplateName = Path.GetFileName(dialog.FileName);
            UpdateStatus();
        });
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
        savedSnapshot = path is null ? null : Snapshot();
        GradesGrid.ItemsSource = value.Grades;
        NotesList.ItemsSource = value.ImportNotes;
        NotesPanel.Visibility = value.ImportNotes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsEnabled = TemplateButton.IsEnabled = true;
        UpdateStatus();
    }

    private void UpdateStatus(string message = "")
    {
        if (project is null)
            return;

        var count = project.Grades.Select(row => (row.Sheet, row.SourceRow)).Distinct().Count();
        var template = project.TemplateName ?? "انتخاب نشده";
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
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "عملیات انجام نشد", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }
}
