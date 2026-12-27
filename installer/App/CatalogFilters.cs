using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MCoop;

internal sealed class CatalogFilters : StackPanel
{
    private readonly DispatcherTimer timer=new() { Interval=TimeSpan.FromMilliseconds(375) };
    private readonly WrapPanel choices=new() { Margin=new Thickness(0,4,0,0) };
    private readonly Dictionary<string,CheckBox[]> groups=new();
    private readonly Dictionary<string,Button> buttons=new();
    private readonly Button clear;
    private bool syncing;
    private string? open;
    internal string[] Sources=>Selected("Sources");
    internal string[] Games=>Selected("Minecraft");
    internal string[] Loaders=>Selected("Loaders");
    internal bool Narrowed=>new[]{"Minecraft","Loaders"}.Any(k=>Selected(k).Length!=groups[k].Length);
    internal bool Accepts(Profile p)=>Games.Contains(p.Game) && Loaders.Contains(p.Loader);
    internal bool Accepts(PackBuild b)=>Games.Contains(b.Game) && Loaders.Contains(b.Loader);
    internal event Action? Changed;
    internal event Action? Search;
    private string[] Selected(string key)=>groups[key].Where(c=>c.IsChecked==true).Select(c=>(string)c.Tag).ToArray();

    internal CatalogFilters(IEnumerable<string> games,IEnumerable<string> loaders,IEnumerable<string> sources)
    {
        var bar=new DockPanel { Margin=new Thickness(0,6,0,0) };
        Children.Add(bar);
        Children.Add(choices);
        clear=new Button { Content="Reset",FontSize=13,MinHeight=30,Padding=new Thickness(10,1,10,1) };
        AutomationProperties.SetName(clear,"Reset search filters");
        clear.Click+=(_,_)=>{ Set(null,null); Changed?.Invoke(); };
        DockPanel.SetDock(clear,Dock.Right);
        bar.Children.Add(clear);
        var tabs=new System.Windows.Controls.Primitives.UniformGrid { Rows=1 };
        bar.Children.Add(tabs);
        Add("Minecraft",games);
        Add("Loaders",loaders);
        Add("Sources",sources);
        Refresh();
        timer.Tick+=(_,_)=>{ Stop(); Search?.Invoke(); };
        Unloaded+=(_,_)=>Stop();

        void Add(string key,IEnumerable<string> values)
        {
            var button=new Button { MinHeight=30,Margin=new Thickness(0,0,5,0),Padding=new Thickness(3,1,3,1),FontSize=13 };
            buttons[key]=button;
            AutomationProperties.SetName(button,"Filter "+key);
            button.Click+=(_,_)=>{
                open=open==key?null:key;
                choices.Children.Clear();
                if(open!=null) foreach(var box in groups[key]) choices.Children.Add(box);
                Refresh();
            };
            tabs.Children.Add(button);
            groups[key]=values.Distinct().Select(value=>{
                var box=MainWindow.VersionCheck(value,key+" filter "+value,true);
                box.Tag=value;
                void Toggle(object sender,RoutedEventArgs args)
                {
                    if(syncing) return;
                    Refresh();
                    Changed?.Invoke();
                }
                box.Checked+=Toggle;
                box.Unchecked+=Toggle;
                return box;
            }).ToArray();
        }
    }

    internal void Set(string? group,string? only)
    {
        syncing=true;
        foreach(var (key,boxes) in groups)
            if(group==null || key==group)
                foreach(var box in boxes) box.IsChecked=only==null || (string)box.Tag==only;
        syncing=false;
        Refresh();
    }

    private void Refresh()
    {
        clear.IsEnabled=false;
        choices.Visibility=open==null?Visibility.Collapsed:Visibility.Visible;
        foreach(var (key,boxes) in groups)
        {
            var selected=Selected(key);
            bool all=selected.Length==boxes.Length;
            clear.IsEnabled|=!all;
            var button=buttons[key];
            var count=all?"All":selected.Length.ToString();
            button.Content=$"{key}  ·  {count}  "+(key==open?"▴":"▾");
            button.ToolTip=selected.Length==0?"None selected":string.Join(", ",selected);
            button.Background=new SolidColorBrush(key==open?Color.FromRgb(49,96,121):
                !all?Color.FromRgb(47,100,68):Color.FromRgb(49,65,75));
        }
    }

    internal void Schedule() { Stop(); timer.Start(); }
    internal void Stop()=>timer.Stop();
}
