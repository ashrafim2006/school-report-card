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
        var courses=new StackPanel();
        var extras=new StackPanel();
        tabs.Items.Add(new TabItem {Header="درس‌ها و ستون‌ها",Content=new ScrollViewer{Content=courses}});
        tabs.Items.Add(new TabItem {Header="اطلاعات فردی",Content=new ScrollViewer{Content=extras}});
        CheckBox Add(Panel panel,string title,bool selected){
            var box=new CheckBox { Content=title, IsChecked=selected, Margin=new Thickness(7) };
            panel.Children.Add(box); return box;
        }
        var choices=new Dictionary<string,List<CheckBox>>();
        foreach(var group in project.Grades.GroupBy(r=>r.Subject)){
            var panel=new WrapPanel();
            courses.Children.Add(new Expander{Header=group.Key,Content=panel,IsExpanded=choices.Count==0,Margin=new Thickness(6)});
            var active=ReportTables.Selected(project,group.Key,group);
            choices[group.Key]=ReportTables.Available(group).Select(k=>Add(panel,k,active.Contains(k))).ToList();
        }
        var detailChoices=project.Grades.GroupBy(r=>(r.Sheet,r.SourceRow)).SelectMany(g=>ReportTables.Details(g).Keys)
            .Distinct().Select(k=>Add(extras,k,project.DetailFields==null || project.DetailFields.Contains(k))).ToArray();
        if(Dialog(owner,"فیلدهای کارنامهٔ پویا و مادر",tabs,640,550).ShowDialog()!=true)return false;
        static List<string> Checked(IEnumerable<CheckBox> boxes)=>boxes.Where(b=>b.IsChecked==true).Select(b=>(string)b.Content).ToList();
        project.SubjectFields=choices.ToDictionary(x=>x.Key,x=>Checked(x.Value));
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
        project.FontPoints=draft.FontPoints; project.SubjectFields=draft.SubjectFields; project.DetailFields=draft.DetailFields;
        project.DecimalDisplay = draft.DecimalDisplay;
        return true;
    }

    private static Window Dialog(Window owner,string title,UIElement content,double width,double height)
    {
        var panel=new DockPanel{Margin=new Thickness(16)};
        var window=new Window {Owner=owner,Title=title,Width=width,Height=height,FlowDirection=FlowDirection.RightToLeft,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel};
        var buttons=new WrapPanel{Margin=new Thickness(0,8,0,0)};
        var ok=new Button{Content="تأیید",Padding=new Thickness(16,5,16,5),IsDefault=true};
        ok.Click+=(_,_)=>window.DialogResult=true;
        buttons.Children.Add(ok); buttons.Children.Add(new Button{Content="انصراف",IsCancel=true,Padding=new Thickness(12,5,12,5)});
        DockPanel.SetDock(buttons,Dock.Bottom); panel.Children.Add(buttons); panel.Children.Add(content);
        return window;
    }
}
