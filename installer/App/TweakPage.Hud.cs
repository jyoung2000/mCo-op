using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MCoop;

public partial class TweakPage
{
    private readonly Dictionary<Profile,HudPreferences> drafts=new();
    private void SaveHud()
    {
        if(hudTargets.Count==0 || !drafts.TryGetValue(Current,out var layout)) return;
        var failures=new List<string>();
        foreach(var profile in hudTargets)
        {
            try {
                var candidate=profile==Current?layout:drafts[profile].WithLayout(layout);
                candidate.Save(profile);
                drafts[profile]=candidate;
            }
            catch(Exception ex) { failures.Add(profile.Name+" • "+ex.Message); }
        }
        Feedback.Text=failures.Count>0?"Unsaved • "+string.Join(" / ",failures):
            hudTargets.Count==1?"HUD saved for "+Current.Name+". Press F7 in a world to adjust it.":
            $"HUD saved for {hudTargets.Count} instances.";
    }

    private void HudEditor()
    {
        Heading.Text="Client HUD";
        Emblem.Source=PixelArt.Glyph("hud");
        Art.Source=PixelArt.Panorama("Client HUD");
        ScopeNote.Text=hudTargets.Count==0?"Check a 26.3 Fabric or NeoForge instance.":
            $"Editing {Current.Name}. Save HUD copies this layout to all checked instances.";
        Hint.Text="Drag widgets or use the arrow keys. Save HUD keeps the layout for this instance.";
        Save.IsEnabled=false;
        if(hudTargets.Count==0)
        {
            Fields.Children.Add(Text("Choose a Minecraft 26.3 Fabric or NeoForge instance under Apply to."));
            return;
        }
        HudPreferences h;
        try {
            foreach(var profile in hudTargets)
                if(!drafts.ContainsKey(profile)) drafts[profile]=HudPreferences.Load(profile);
            h=drafts[Current];
        } catch(Exception ex) { Feedback.Text=ex.Message; return; }
        Save.IsEnabled=true;
        if(hudTargets.Count>1)
        {
            Save.Content=$"Save HUD ({hudTargets.Count})";
            Feedback.Text=$"Save copies the layout from {Current.Name} to all {hudTargets.Count} checked instances.";
        }
        SamplePanel.Children.Add(Text("Drag widgets to place them. Use arrow keys for fine adjustments."));
        var shortcut=Text("F7   •   Edit in game");
        shortcut.Foreground=Brushes.LightGreen;
        shortcut.FontWeight=FontWeights.Bold;
        SamplePanel.Children.Add(shortcut);
        PageBanner.Visibility=Visibility.Collapsed;
        // Keep the same virtual game screen and pointer coordinates at every editor size.
        var canvas=new Canvas { Width=640,Height=360,ClipToBounds=true,Background=new ImageBrush(Poster("hud-world")){Stretch=Stretch.Uniform} };
        var frame=new Viewbox { Child=canvas,Stretch=Stretch.Uniform };
        var editor=new DockPanel { MinHeight=400 };
        var controls=new StackPanel();
        DockPanel.SetDock(controls,Dock.Bottom);
        editor.Children.Add(controls);
        editor.Children.Add(new Border { Background=ColorOf("#0C141B"),Child=frame });
        void Embed()
        {
            editor.SetBinding(HeightProperty,new System.Windows.Data.Binding("ActualHeight"){Source=Scroll});
            Fields.Margin=new Thickness(0,0,5,0);
            Fields.Children.Add(editor);
        }
        Embed();
        var keyNames=Tweaks.ProfileKeys(Current);
        string KeyName(string id)
        {
            var value=keyNames.GetValueOrDefault(id,"?");
            return value switch { "mouse.left"=>"LMB","mouse.right"=>"RMB","unknown"=>"–",_=>value.ToUpperInvariant() };
        }
        var checks=new Dictionary<string,CheckBox>();
        var tabs=new WrapPanel { Margin=new Thickness(0,7,0,3) };
        controls.Children.Add(tabs);
        string[] captions=["FPS","Coordinates","Direction","Ping","Armor","Clock","Clicks/s","Keystrokes",
            "Armor status","Block info","Target HP","Last death","Potions","Totems","Attack","TNT timer","Item count","Speed","Saturation","Playtime","Memory","Pack display","Light","Arrows"];
        string[] sample=["144 FPS","XYZ  128  64  −32","Facing  NW","Ping  32 ms","Armor  18","14:20","CPS  6 / 2","",
            "Armor  99%  85%  61%  72%","Block  Oak Leaves","Cow  8/10 HP","Death  50  70  42","Speed 1:22","Totems  2","Attack  82%","TNT  2.6s","Held item  64","Speed  4.3 m/s","Saturation  8.5","Session  42m","Heap  1230 MB","Pack  Default","Light  14","Arrows  32"];
        string[] colors=["#87EF95","#65DCFF","#FFCD58","#FF8797","#CA9FFF","#FFFFFF"];
        void Draw()
        {
            canvas.Children.Clear();
            var accent=ColorOf(colors[h.Color]);
            if(!h.Tiles.Values.Any(t=>t.Visible))
            {
                var starter=new Button { Content="+  Starter layout",Background=ColorOf("#397431"),MinHeight=38,
                    ToolTip="Show FPS, coordinates and keystrokes. You can drag or disable them before saving." };
                AutomationProperties.SetName(starter,"Starter layout");
                starter.Click+=(_,_)=>{
                    foreach(string key in new[]{"FPS","Coordinates","Keystrokes"}) checks[key].IsChecked=true;
                };
                Canvas.SetLeft(starter,12);Canvas.SetTop(starter,12);canvas.Children.Add(starter);
            }
            for(int i=0;i<sample.Length;i++)
            {
                var tile=h.Tiles[HudPreferences.Widgets[i]];
                if(!tile.Visible) continue;
                TextBlock Cap(string text,double width=double.NaN)=>new() {Text=text,Width=width,
                    TextAlignment=TextAlignment.Center,Padding=new Thickness(4,1,4,1),Foreground=accent,
                    Background=h.Background?ColorOf("#DA0D141C"):Brushes.Transparent,FontFamily=new FontFamily("Consolas"),
                    FontSize=13,FontWeight=FontWeights.Bold,TextTrimming=TextTrimming.CharacterEllipsis };
                var box=new Border { Focusable=true,Cursor=Cursors.SizeAll,Background=Brushes.Transparent,
                    ToolTip=captions[i]+"  •  Drag or use arrow keys",LayoutTransform=new ScaleTransform(h.Scale/100d,h.Scale/100d) };
                AutomationProperties.SetName(box,"Move "+captions[i]);
                if(HudPreferences.Widgets[i]=="KEYS")
                {
                    var keys=new StackPanel();
                    void KeyRow(params string[] ids)
                    {
                        var line=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                        foreach(string id in ids) {
                            var cap=Cap(KeyName(id),ids.Length==1 && id=="forward"?26:81/ids.Length-1);
                            cap.Margin=new Thickness(0,0,1,1);
                            line.Children.Add(cap);
                        }
                        keys.Children.Add(line);
                    }
                    KeyRow("forward");KeyRow("left","back","right");KeyRow("attack","use");KeyRow("jump");
                    box.Child=keys;
                }
                else
                {
                    box.Child=Cap(sample[i]);
                    box.BorderBrush=accent;
                    box.BorderThickness=new Thickness(2,0,0,0);
                }
                box.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                double x=Math.Max(1,canvas.ActualWidth-box.DesiredSize.Width),y=Math.Max(1,canvas.Height-box.DesiredSize.Height);
                Canvas.SetLeft(box,x*tile.X/1000);Canvas.SetTop(box,y*tile.Y/1000);
                box.KeyDown+=(_,e)=>{
                    int dx=e.Key==Key.Left?-1:e.Key==Key.Right?1:0;
                    int dy=e.Key==Key.Up?-1:e.Key==Key.Down?1:0;
                    if(dx==0 && dy==0) return;
                    tile.X=Math.Clamp(tile.X+dx*10,0,1000);
                    tile.Y=Math.Clamp(tile.Y+dy*10,0,1000);
                    Canvas.SetLeft(box,x*tile.X/1000);Canvas.SetTop(box,y*tile.Y/1000);
                    e.Handled=true;
                };
                Point start=default;
                box.MouseLeftButtonDown+=(_,e)=>{box.Focus();start=e.GetPosition(box);box.CaptureMouse();Panel.SetZIndex(box,2);};
                box.MouseMove+=(_,e)=>{
                    if(!box.IsMouseCaptured) return;
                    var pos=e.GetPosition(canvas);
                    double left=Math.Clamp(pos.X-start.X,0,x),top=Math.Clamp(pos.Y-start.Y,0,y);
                    tile.X=(int)Math.Round(left*1000/x);tile.Y=(int)Math.Round(top*1000/y);
                    Canvas.SetLeft(box,left); Canvas.SetTop(box,top);
                };
                box.MouseLeftButtonUp+=(_,_)=>box.ReleaseMouseCapture();
                canvas.Children.Add(box);
            }
            double cx=canvas.ActualWidth/2,cy=canvas.Height/2;
            int radius=h.Shape=="VANILLA"?5:h.Size;
            var points=new List<(int X,int Y)>();
            for(int x=-radius;x<=radius;x++) for(int y=-radius;y<=radius;y++)
            {
                int a=Math.Abs(x),b=Math.Abs(y);
                if(h.Shape switch {
                    "DOT"=>x*x+y*y<=(radius/2)*(radius/2),
                    "RING"=>Math.Abs(Math.Sqrt(x*x+y*y)-radius)<0.55,
                    "CORNERS"=>Math.Max(a,b)==radius && Math.Min(a,b)>=h.Gap,
                    "PLUS"=>(x==0 || y==0) && Math.Max(a,b)>=h.Gap,
                    _=>x==0 || y==0 }) points.Add((x,y));
            }
            foreach(int d in h.Outline?new[]{3,1}:new[]{1})
                foreach(var (x,y) in points) {
                    var dot=new Border{Width=d,Height=d,Background=d==3?Brushes.Black:h.Shape=="VANILLA"?Brushes.White:accent,IsHitTestVisible=false};
                    Canvas.SetLeft(dot,cx+x-(d-1)/2);Canvas.SetTop(dot,cy+y-(d-1)/2);canvas.Children.Add(dot);
                }
        }
        canvas.SizeChanged+=(_,_)=>Draw();
        var options=new WrapPanel { Margin=new Thickness(0,6,0,6) };
        var combat=new WrapPanel { Margin=options.Margin };
        var stats=new WrapPanel { Margin=options.Margin };
        controls.Children.Add(options);
        controls.Children.Add(combat);
        controls.Children.Add(stats);
        void Check(Panel parent,string label,bool initial,Action<bool> update)
        {
            var check=MainWindow.VersionCheck(label,label,initial);
            check.Checked+=(_,_)=>{update(true);Draw();};
            check.Unchecked+=(_,_)=>{update(false);Draw();};
            check.Margin=new Thickness(0,2,6,2);
            checks[label]=check;
            parent.Children.Add(check);
        }
        for(int i=0;i<captions.Length;i++)
        {
            var tile=h.Tiles[HudPreferences.Widgets[i]];
            Check(i<8?options:i<16?combat:stats,captions[i],tile.Visible,v=>tile.Visible=v);
        }
        var reset=new Button { Content="Reset positions",ToolTip="Reset positions for all widget groups",Padding=new Thickness(7,1,7,1),Background=ColorOf("#364D5F") };
        reset.Click+=(_,_)=>{ foreach(var (id,t) in new HudPreferences().Tiles){h.Tiles[id].X=t.X;h.Tiles[id].Y=t.Y;} Draw(); };
        tabs.Children.Add(reset);
        var style=new WrapPanel();
        var aim=new WrapPanel();
        controls.Children.Add(aim);
        controls.Children.Add(style);
        var expand=new Button { Content="Expand preview",Background=ColorOf("#275E70"),Padding=new Thickness(10,2,10,2),
            Margin=new Thickness(0,0,6,3),MinHeight=36,ToolTip="Edit the full frame. Esc returns to Client HUD." };
        tabs.Children.Insert(0,expand);
        Border? host=null;
        void Restore()
        {
            if(host==null) return;
            host.KeyDown-=ExitPreview;
            host.Child=null;
            host.Visibility=Visibility.Collapsed;
            host=null;
            expand.Content="Expand preview";
            Embed();
            expand.Focus();
        }
        void ExitPreview(object sender,KeyEventArgs e)
        {
            if(e.Key!=Key.Escape) return;
            e.Handled=true;
            Restore();
        }
        expand.Click+=(_,_)=>{
            if(host!=null) { Restore(); return; }
            if(Window.GetWindow(this) is not MainWindow window) return;
            host=window.HudPreviewHost;
            Fields.Children.Remove(editor);
            editor.ClearValue(HeightProperty);
            expand.Content="Done";
            host.Child=editor;
            host.Visibility=Visibility.Visible;
            host.KeyDown+=ExitPreview;
            expand.Focus();
        };
        var sections=new[]{("Widgets",options),("Combat",combat),("Stats",stats),("Crosshair",aim),("Style & zoom",style)};
        void SelectSection(WrapPanel active)
        {
            foreach(var (_,section) in sections) section.Visibility=active==section?Visibility.Visible:Visibility.Collapsed;
            foreach(var item in tabs.Children.OfType<Button>().Where(b=>b.Tag is WrapPanel))
                item.Background=ColorOf(item.Tag==active?"#397431":"#35464E");
            reset.Visibility=active==options || active==combat || active==stats?Visibility.Visible:Visibility.Collapsed;
        }
        foreach(var (name,section) in sections)
        {
            var item=new Button {Content=name,Tag=section,MinHeight=36,Margin=new Thickness(0,0,6,3),Padding=new Thickness(10,2,10,2)};
            item.Click+=(_,_)=>SelectSection(section);
            tabs.Children.Insert(tabs.Children.Count-1,item);
        }
        SelectSection(options);
        ComboBox? gapPicker=null;
        void Picker(string title,string[] items,int index,Action<int> update)
        {
            var group=new StackPanel { Margin=new Thickness(0,3,8,8) };
            group.Children.Add(Text(title));
            var combo=new ComboBox { ItemsSource=items,SelectedIndex=index,MinWidth=120,Height=36 };
            if(title=="Gap") gapPicker=combo;
            AutomationProperties.SetName(combo,title);
            combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0){update(combo.SelectedIndex);Draw();}};
            group.Children.Add(combo);(title is "Crosshair shape" or "Radius" or "Gap"?aim:style).Children.Add(group);
        }
        Picker("Crosshair shape",["Vanilla","Plus","Dot","Ring","Corners"],Array.IndexOf(HudPreferences.Shapes,h.Shape),i=>h.Shape=HudPreferences.Shapes[i]);
        var swatches=new List<Button>();
        foreach(var parent in new[]{aim,style})
        {
            var group=new StackPanel {Margin=new Thickness(0,3,8,4)};
            group.Children.Add(Text("Accent"));
            var palette=new WrapPanel();
            group.Children.Add(palette);
            parent.Children.Add(group);
            for(int i=0;i<colors.Length;i++)
            {
                int index=i;
                var name=new[]{"Mint","Aqua","Gold","Rose","Lilac","White"}[i];
                var swatch=new Button { Width=34,Height=36,Padding=new Thickness(0),Margin=new Thickness(0,0,3,0),
                    Content=h.Color==i?"✓":"",Foreground=Brushes.Black,Background=ColorOf(colors[i]),Tag=i,ToolTip=name };
                AutomationProperties.SetName(swatch,name+" accent");
                swatch.Click+=(_,_)=>{
                    h.Color=index;
                    foreach(var b in swatches) b.Content=(int)b.Tag==index?"✓":"";
                    Draw();
                };
                swatches.Add(swatch);
                palette.Children.Add(swatch);
            }
        }
        Picker("HUD scale",["75%","100%","125%","150%","175%"],(h.Scale-75)/25,i=>h.Scale=75+i*25);
        Picker("Hold to zoom",["Off","2×","4×","8×"],Array.IndexOf(new[]{1,2,4,8},h.Zoom),i=>h.Zoom=1<<i);
        Picker("Zoom key",Enumerable.Range('A',26).Select(c=>((char)c).ToString()).ToArray(),h.ZoomKey-4,i=>h.ZoomKey=i+4);
        Picker("Radius",Enumerable.Range(2,9).Select(n=>n.ToString()).ToArray(),h.Size-2,i=>{
            h.Size=i+2; h.Gap=Math.Min(h.Gap,h.Size-1);
            if(gapPicker!=null)
            {
                gapPicker.ItemsSource=Enumerable.Range(0,h.Size).Select(n=>n.ToString()).ToArray();
                gapPicker.SelectedIndex=h.Gap;
            }
        });
        Picker("Gap",Enumerable.Range(0,h.Size).Select(n=>n.ToString()).ToArray(),h.Gap,i=>h.Gap=i);
        Check(style,"Panels",h.Background,v=>h.Background=v);
        Check(aim,"Outline",h.Outline,v=>h.Outline=v);
        Draw();
    }
}
