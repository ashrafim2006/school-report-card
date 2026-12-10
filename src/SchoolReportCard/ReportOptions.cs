using System.Windows;
using System.Windows.Controls;

namespace SchoolReportCard;

internal static class ReportOptions
{
    internal sealed record DecimalChoice(string Label, DecimalDisplay Value);
    internal static IReadOnlyList<DecimalChoice> DecimalChoices { get; } =
        [new("نقطه (۱۷.۵)", DecimalDisplay.Point), new("اسلش (۱۷/۵)", DecimalDisplay.Slash)];

    internal static DecimalDisplay DecimalValue(ComboBox picker) =>
        picker.SelectedValue is DecimalDisplay.Slash ? DecimalDisplay.Slash : DecimalDisplay.Point;

    internal static string? Sheet(Window owner,string[] sheets)
    {
        if(sheets.Length==1)return sheets[0];
        var picker=new ListBox { ItemsSource=sheets, SelectedIndex=0, MinHeight=100 };
        var dialog=Dialog(owner,"انتخاب برگه برای این پروژه",picker,380,360);
        return dialog.ShowDialog()==true ? picker.SelectedItem as string : null;
    }

    internal static bool Fields(Window owner,ReportProject project)
    {
        var tabs=new TabControl();
        var courses=new WrapPanel { Margin = new Thickness(12) };
        var extras=new StackPanel();
        tabs.Items.Add(new TabItem {Header="ستون‌های مشترک همهٔ درس‌ها",Content=new ScrollViewer{Content=courses}});
        tabs.Items.Add(new TabItem {Header="اطلاعات فردی",Content=new ScrollViewer{Content=extras}});
        CheckBox Add(Panel panel,string title,bool selected){
            var box=new CheckBox { Content=title, IsChecked=selected, Margin=new Thickness(7) };
            panel.Children.Add(box); return box;
        }
        var active=ReportTables.SelectedLessons(project);
        var choices=ReportTables.Metrics.Select(metric=>Add(courses,metric,active.Contains(metric))).ToArray();
        var detailChoices=project.Grades.GroupBy(r=>(r.Sheet,r.SourceRow)).SelectMany(g=>ReportTables.Details(g).Keys)
            .Distinct().Select(k=>Add(extras,k,project.DetailFields==null || project.DetailFields.Contains(k))).ToArray();
        if(Dialog(owner,"فیلدهای کارنامهٔ پویا و مادر",tabs,640,550).ShowDialog()!=true)return false;
        static List<string> Checked(IEnumerable<CheckBox> boxes)=>boxes.Where(b=>b.IsChecked==true).Select(b=>(string)b.Content).ToList();
        project.LessonFields=Checked(choices);
        project.DetailFields=Checked(detailChoices);
        return true;
    }

    internal static bool Preview(Window owner,ReportProject project,GradeRow[] rows)
    {
        var draft=project.CopySettings();
        var panel=new DockPanel();
        var viewer=new FlowDocumentPageViewer();
        void Refresh()=>viewer.Document=ReportTables.Document(draft,rows);
        var controls=new WrapPanel();
        var size=new ComboBox {ItemsSource=Enumerable.Range(8,17).ToArray(),SelectedItem=draft.FontPoints,MinWidth=56};
        size.SelectionChanged+=(_,_)=>{ if(size.SelectedItem is int n){draft.FontPoints=n; Refresh();} };
        controls.Children.Add(new Label{Content="اندازهٔ قلم (پوینت)"}); controls.Children.Add(size);
        var decimalPicker = new ComboBox
        {
            ItemsSource = DecimalChoices, DisplayMemberPath = "Label", SelectedValuePath = "Value",
            SelectedValue = draft.DecimalDisplay, MinWidth = 115
        };
        decimalPicker.SelectionChanged += (_, _) => { draft.DecimalDisplay = DecimalValue(decimalPicker); Refresh(); };
        controls.Children.Add(new Label { Content = "نمایش ممیز" });
        controls.Children.Add(decimalPicker);
        if(draft.TemplateId!="advisor"){
            var edit=new Button{Content="انتخاب فیلدها",Padding=new Thickness(10,4,10,4)};
            edit.Click+=(_,_)=>{if(Fields(Window.GetWindow(panel),draft))Refresh();};
            controls.Children.Add(edit);
        }
        DockPanel.SetDock(controls,Dock.Top); panel.Children.Add(controls); panel.Children.Add(viewer);
        Refresh();
        if(Dialog(owner,"پیش‌نمایش و تأیید تنظیمات گزارش",panel,950,760).ShowDialog()!=true)return false;
        project.FontPoints=draft.FontPoints; project.LessonFields=draft.LessonFields; project.DetailFields=draft.DetailFields;
        project.DecimalDisplay = draft.DecimalDisplay;
        return true;
    }

    private static Window Dialog(Window owner,string title,UIElement content,double width,double height)
    {
        var panel=new DockPanel{Margin=new Thickness(18)};
        var window=new Window {Owner=owner,Title=title,Width=width,Height=height,FlowDirection=FlowDirection.RightToLeft,
            FontFamily=new System.Windows.Media.FontFamily("Segoe UI"),FontSize=14,
            Background=Application.Current?.TryFindResource("AppBackground") as System.Windows.Media.Brush ?? System.Windows.Media.Brushes.WhiteSmoke,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel};
        var buttons=new WrapPanel{Margin=new Thickness(0,14,0,0)};
        var ok=new Button{Content="تأیید",IsDefault=true,Margin=new Thickness(0,0,8,0)};
        if (Application.Current?.TryFindResource("PrimaryButton") is Style primaryStyle) ok.Style=primaryStyle;
        ok.Click+=(_,_)=>window.DialogResult=true;
        buttons.Children.Add(ok); buttons.Children.Add(new Button{Content="انصراف",IsCancel=true});
        DockPanel.SetDock(buttons,Dock.Bottom); panel.Children.Add(buttons); panel.Children.Add(content);
        return window;
    }
}
