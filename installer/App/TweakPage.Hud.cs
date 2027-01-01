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
        try {
            drafts[Current].Save(Current);
            Feedback.Text="HUD saved for "+Current.Name+". Press F7 in a world to adjust it.";
        }
        catch(Exception ex) { Feedback.Text=ex.Message; }
    }

    private void HudGuide()
    {
        Heading.Text="Client HUD";
        Emblem.Source=PixelArt.Glyph("hud");
        Art.Source=PixelArt.Panorama("Client HUD");
        ScopeNote.Text="HUD settings belong to this instance only.";
        Hint.Text="Choose widgets, drag them in the preview and save. F7 edits the same layout in game.";
        Save.IsEnabled=false;
        if(Current.Game!="26.3" || Current.Loader is not ("Fabric" or "NeoForge"))
        {
            Fields.Children.Add(Text("Choose a Minecraft 26.3 Fabric or NeoForge instance under Apply to."));
            return;
        }
        HudPreferences h;
        try {
            if(!drafts.TryGetValue(Current,out h!)) drafts[Current]=h=HudPreferences.Load(Current);
        } catch(Exception ex) { Feedback.Text=ex.Message; return; }
        Save.IsEnabled=true;
        StartDemo(SamplePanel,"hud","F7 in game",104);
        Hint.Text="Choose widgets, drag them in the preview and save. F7 edits the same layout in game.";
        var canvas=new Canvas { Height=184,ClipToBounds=true,Background=new ImageBrush(Poster("shader")){Stretch=Stretch.UniformToFill} };
        Fields.Children.Add(canvas);
        string[] captions=["FPS","Coordinates","Direction","Ping","Armor","Clock","Clicks/s","Keystrokes"];
        string[] sample=["144 FPS","128  64  −32","NW","32 ms","Armor  18","14:20","6 | 2 CPS","   W\nA S D"];
        string[] colors=["#87EF95","#65DCFF","#FFCD58","#FF8797","#CA9FFF","#FFFFFF"];
        void Draw()
        {
            canvas.Children.Clear();
            var accent=ColorOf(colors[h.Color]);
            if(!h.Tiles.Values.Any(t=>t.Visible))
            {
                var help=Text("Select a widget below to place it here");
                help.Background=ColorOf("#DC14232B"); help.Padding=new Thickness(10,5,10,5);
                Canvas.SetLeft(help,12);Canvas.SetTop(help,12);canvas.Children.Add(help);
            }
            for(int i=0;i<sample.Length;i++)
            {
                var tile=h.Tiles[HudPreferences.Widgets[i]];
                if(!tile.Visible) continue;
                var box=new TextBlock { Text=sample[i],Padding=new Thickness(5,2,5,2),Foreground=accent,
                    Background=h.Background?ColorOf("#DA0D141C"):Brushes.Transparent,FontFamily=new FontFamily("Consolas"),
                    FontSize=13*h.Scale/100d,FontWeight=FontWeights.Bold,Cursor=Cursors.SizeAll };
                box.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                double x=Math.Max(1,canvas.ActualWidth-box.DesiredSize.Width),y=Math.Max(1,canvas.Height-box.DesiredSize.Height);
                Canvas.SetLeft(box,x*tile.X/1000);Canvas.SetTop(box,y*tile.Y/1000);
                Point start=default;
                box.MouseLeftButtonDown+=(_,e)=>{start=e.GetPosition(box);box.CaptureMouse();Panel.SetZIndex(box,2);};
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
        Fields.Children.Add(options);
        void Check(Panel parent,string label,bool initial,Action<bool> update)
        {
            var check=MainWindow.VersionCheck(label,label,initial);
            check.Checked+=(_,_)=>{update(true);Draw();};
            check.Unchecked+=(_,_)=>{update(false);Draw();};
            parent.Children.Add(check);
        }
        for(int i=0;i<captions.Length;i++)
        {
            var tile=h.Tiles[HudPreferences.Widgets[i]];
            Check(options,captions[i],tile.Visible,v=>tile.Visible=v);
        }
        var reset=new Button { Content="Reset positions",Padding=new Thickness(7,1,7,1),Background=ColorOf("#364D5F") };
        reset.Click+=(_,_)=>{ foreach(var (id,t) in new HudPreferences().Tiles){h.Tiles[id].X=t.X;h.Tiles[id].Y=t.Y;} Draw(); };
        options.Children.Add(reset);
        var style=new WrapPanel();
        ComboBox? gapPicker=null;
        void Picker(string title,string[] items,int index,Action<int> update)
        {
            var group=new StackPanel { Margin=new Thickness(0,3,8,8) };
            group.Children.Add(Text(title));
            var combo=new ComboBox { ItemsSource=items,SelectedIndex=index,MinWidth=120,Height=36 };
            if(title=="Gap") gapPicker=combo;
            AutomationProperties.SetName(combo,title);
            combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0){update(combo.SelectedIndex);Draw();}};
            group.Children.Add(combo);style.Children.Add(group);
        }
        Picker("Crosshair",["Vanilla","Plus","Dot","Ring","Corners"],Array.IndexOf(HudPreferences.Shapes,h.Shape),i=>h.Shape=HudPreferences.Shapes[i]);
        Picker("Accent",["Mint","Aqua","Gold","Rose","Lilac","White"],h.Color,i=>h.Color=i);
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
        Check(style,"Outline",h.Outline,v=>h.Outline=v);
        Fields.Children.Add(new Expander { Header="Crosshair, style and zoom",Content=style,Foreground=Brushes.White });
        Draw();
    }
}
