using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace SchoolReportCard;

public partial class ReportPreview : Window
{
    private readonly IReadOnlyList<GradeRow> rows;
    private bool initializing = true;
    internal ReportProject Draft { get; }

    internal ReportPreview(ReportProject project, IReadOnlyList<GradeRow> rows)
    {
        this.rows = rows;
        Draft = new ReportProject
        {
            TemplateId = project.TemplateId,
            FontPoints = project.FontPoints,
            DecimalDisplay = project.DecimalDisplay,
            ReportFontFamily = project.ReportFontFamily,
            BoldFinalGrades = project.BoldFinalGrades,
            BoldStudentResults = project.BoldStudentResults,
            FieldOffsets = new(project.FieldOffsets)
        };

        InitializeComponent();
        Page.Width = TemplateReport.LayoutWidth;
        Page.Height = TemplateReport.LayoutHeight;
        using var asset = TemplateReport.OpenAsset("TemplatePreview.png");
        Backdrop.Source = BitmapFrame.Create(asset, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        StudentName.Text = $"نمونه: {rows[0].Student}";
        FieldPicker.ItemsSource = TemplateReport.Fields;
        FieldPicker.SelectedIndex = 0;
        FontPicker.ItemsSource = new[] { Draft.ReportFontFamily, "B Nazanin" }.Concat(TemplateReport.FontFamilies)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        FontPicker.SelectedIndex = 0;
        SizePicker.ItemsSource=Enumerable.Range(8,17).ToArray();
        SizePicker.SelectedItem=Math.Clamp(Draft.FontPoints,8,24);
        DecimalPicker.ItemsSource = ReportOptions.DecimalChoices;
        DecimalPicker.SelectedValue = Draft.DecimalDisplay;
        BoldGrades.IsChecked = Draft.BoldFinalGrades;
        BoldResults.IsChecked = Draft.BoldStudentResults;
        initializing = false;
        AppearanceChanged(this, new RoutedEventArgs());
        UpdateMarker();
    }

    private void AppearanceChanged(object sender, RoutedEventArgs e)
    {
        if (initializing || FontPicker.SelectedItem is not string font) return;
        Draft.ReportFontFamily = font;
        Draft.FontPoints=SizePicker.SelectedItem is int size?size:12;
        Draft.DecimalDisplay = ReportOptions.DecimalValue(DecimalPicker);
        Draft.BoldFinalGrades = BoldGrades.IsChecked == true;
        Draft.BoldStudentResults = BoldResults.IsChecked == true;
        var resolved = TemplateReport.ResolveFont(font);
        FontNotice.Text = string.Equals(resolved, font, StringComparison.OrdinalIgnoreCase) ? "" : $"فونت جایگزین: {resolved}";
        RefreshPreview();
    }

    private void FieldChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!initializing) UpdateMarker();
    }

    private void PlaceField(object sender, MouseButtonEventArgs e)
    {
        if (FieldPicker.SelectedItem is not TemplateReport.LayoutField field) return;
        var point = e.GetPosition(Page);
        var lastRowOffset = field.Y == 349 ? 1178 - 349 : 0;
        var centerX = Math.Clamp(point.X, field.Width / 2, Page.Width - field.Width / 2);
        var centerY = Math.Clamp(point.Y, 30, Page.Height - lastRowOffset - 30);
        Draft.FieldOffsets[field.Id] = new FieldOffset(centerX - field.X, centerY - field.Y);
        RefreshPreview();
        UpdateMarker();
    }

    private void ResetField(object sender, RoutedEventArgs e)
    {
        if (FieldPicker.SelectedItem is not TemplateReport.LayoutField field) return;
        Draft.FieldOffsets.Remove(field.Id);
        RefreshPreview();
        UpdateMarker();
    }

    private void UpdateMarker()
    {
        if (FieldPicker.SelectedItem is not TemplateReport.LayoutField field) return;
        var offset = Draft.FieldOffsets.GetValueOrDefault(field.Id);
        Canvas.SetLeft(Marker, field.X + (offset?.X ?? 0) - Marker.Width / 2);
        Canvas.SetTop(Marker, field.Y + (offset?.Y ?? 0) - Marker.Height / 2);
    }

    private void RefreshPreview() => Overlay.Source = TemplateReport.RenderStudent(Draft, rows);

    private void Confirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
