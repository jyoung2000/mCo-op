using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MCoop;

public partial class MainWindow
{
    private void CloseTweaks()
    {
        TweakMenu.Content=null;
        TweakMenu.Visibility=Visibility.Collapsed;
        LibrarySidebar.Visibility=LibraryBody.Visibility=Visibility.Visible;
    }

    private void TweaksClick(object sender,RoutedEventArgs e)
    {
        if (scanning!=null || installing || launching) return;
        var profiles=result.Plans.Where(p=>!p.SharedFolder && p.Profile.SetupIssue==null &&
            p.State!=State.Blocked && !games.ContainsKey(p.Profile.Folder) && !Installer.InUse(p.Profile))
            .Select(p=>p.Profile).OrderByDescending(IntegratedPrism.Default.Owns).ThenBy(p=>p.Name).ToArray();
        if (profiles.Length==0) { Message("Close Minecraft or create an instance to edit Tweaks."); return; }
        try
        {
            var page=new TweakPage(profiles,CloseTweaks,(profile,kind,loader)=>{
                var browser=new ContentBrowser(profile,Roots,kind,loader);
                var window=Dialog("MCo-op  •  "+profile.Name,browser,975,720);
                window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width-16);
                window.MinWidth=760;
                window.ShowDialog();
                return browser.SelectedFile;
            });
            TweakMenu.Content=page;
            LibrarySidebar.Visibility=LibraryBody.Visibility=Visibility.Collapsed;
            TweakMenu.Visibility=Visibility.Visible;
        }
        catch(Exception ex) { Message("Could not open Tweaks. "+ex.Message); }
    }
}

public partial class TweakPage : UserControl
{
    private readonly Profile[] profiles;
    private readonly Action close;
    private readonly Func<Profile,ContentKind,bool,string?> browse;
    private readonly TweakPreset preset=Tweaks.Default.Load();
    private string tab="settings";
    private bool ready;
    private Profile Current=>profiles[Targets.SelectedIndex];
    private TweakSet Group=>Scope.SelectedIndex==0?preset.Shared:preset.For(Current.Game);
    private static Brush ColorOf(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    public TweakPage(Profile[] profiles,Action close,Func<Profile,ContentKind,bool,string?> browse)
    {
        this.profiles=profiles;
        this.close=close;
        this.browse=browse;
        InitializeComponent();
        foreach(var b in new[]{Settings,Binds,Shaders,Textures})
        {
            var name=(string)b.Content;
            AutomationProperties.SetName(b,name);
            b.Padding=new Thickness(4,2,4,2);
            b.FontSize=14;
            var line=new StackPanel { Orientation=Orientation.Horizontal };
            line.Children.Add(PixelArt.MenuIcon((string)b.Tag,22));
            line.Children.Add(new TextBlock { Text=name,VerticalAlignment=VerticalAlignment.Center });
            b.Content=line;
        }
        foreach(var p in profiles) Targets.Items.Add(new ComboBoxItem {
            Content=$"{p.Name}  •  {p.Game}  •  {p.Loader}", ToolTip=p.Folder });
        Auto.IsChecked=preset.Enabled;
        Targets.SelectedIndex=Scope.SelectedIndex=0;
        ready=true;
        RenderPage();
    }

    private void Back(object sender,RoutedEventArgs e)=>close();
    private void ChangeTarget(object sender,SelectionChangedEventArgs e) { if(ready) RenderPage(); }
    private void ChangeScope(object sender,SelectionChangedEventArgs e) { if(ready) RenderPage(); }
    private int priorScope;
    private void Tab(object sender,RoutedEventArgs e)
    {
        bool wasTexture=tab=="texture";
        if(!wasTexture) priorScope=Scope.SelectedIndex;
        tab=(string)((Button)sender).Tag;
        if(wasTexture && tab!="texture") Scope.SelectedIndex=priorScope;
        if(tab=="texture") Scope.SelectedIndex=1;
        RenderPage();
    }

    private void RenderPage()
    {
        previewRequest?.Cancel();
        Fields.Children.Clear();
        Scroll.ScrollToHome();
        var p=Current;
        VersionScope.Content="Only "+p.Game;
        Scope.IsEnabled=tab!="texture";
        ScopeNote.Text=tab=="texture" ? "Texture packs are saved by Minecraft version."
            : Scope.SelectedIndex==0 ? "Shared across instances. Version overrides take priority."
            : "Only "+p.Game+". Clear an override to inherit the shared choice.";
        foreach(var item in new[]{Settings,Binds,Shaders,Textures})
            item.Background=ColorOf((string)item.Tag==tab?"#37744B":"#35464E");
        Heading.Text=tab switch { "keys"=>"Keybinds", "shader"=>"Shaders", "texture"=>"Texture packs", _=>"Game settings" };
        Hint.Text=tab switch {
            "keys"=>"Pick a key or mouse button. Unchecked actions keep their current binding.",
            "shader"=>"Share a shader ZIP across supported loaders or override it for this version.",
            "texture"=>"Select the active texture pack for "+p.Game+". Built-in packs stay enabled.",
            _=>"Select the settings you want the launcher to manage."
        };
        Art.Source=PixelArt.Panorama(Heading.Text);
        Emblem.Source=PixelArt.Glyph(tab);
        try
        {
            if(tab=="settings")
            {
                SliderField("fov","Field of view",30,110,70,1,"°");
                SliderField("mouseSensitivity","Mouse sensitivity",0,100,50,1,"%");
                SliderField("renderDistance","Render distance",2,32,12,1," chunks");
                SliderField("maxFps","Frame limit",10,260,120,10," FPS");
                SliderField("gamma","Brightness",0,100,50,1,"%");
                Switch("autoJump","Auto-jump",false);
                Switch("bobView","View bobbing",true);
                Switch("enableVsync","Vertical sync",true);
                Switch("fullscreenModeEnabled","Fullscreen",false);
            }
            else if(tab=="keys") KeyFields();
            else Packs(tab=="shader"?ContentKind.Shader:ContentKind.ResourcePack);
        }
        catch(Exception ex) { Feedback.Text=ex.Message; }
    }

    private DockPanel Row()
    {
        var panel=new DockPanel();
        Fields.Children.Add(new Border { Child=panel,Background=ColorOf("#26353E"),BorderBrush=ColorOf("#354B55"),
            BorderThickness=new Thickness(1),Margin=new Thickness(0,0,0,6),Padding=new Thickness(12,8,12,8) });
        return panel;
    }

    private (DockPanel,CheckBox) Choice(string key,string title,Func<string> value)
    {
        var group=Group;
        var row=Row();
        if(tab=="settings") row.Children.Add(PixelArt.MenuIcon(key,22));
        var use=new CheckBox { Content=title,Foreground=Brushes.White,IsChecked=group.Values.ContainsKey(key),
            VerticalAlignment=VerticalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center,
            Width=184,FontWeight=FontWeights.SemiBold, ToolTip="Manage "+title };
        use.Checked+=(_,_)=>group.Values[key]=value();
        use.Unchecked+=(_,_)=>group.Values.Remove(key);
        row.Children.Add(use);
        return (row,use);
    }
    private string? Initial(string key)=>Group.Values.GetValueOrDefault(key)??preset.Shared.Values.GetValueOrDefault(key);

    private void SliderField(string key,string title,int low,int high,int fallback,int step,string suffix)
    {
        var control=new Slider { Minimum=low,Maximum=high,TickFrequency=step,IsSnapToTickEnabled=true,
            Value=int.TryParse(Initial(key),out int n)?n:fallback,VerticalAlignment=VerticalAlignment.Center };
        AutomationProperties.SetName(control,title+" value");
        string Value()=>((int)control.Value).ToString();
        var (row,use)=Choice(key,title,Value);
        var text=new TextBlock { Text=Value()+suffix,Width=102,TextAlignment=TextAlignment.Right,
            VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.Wheat,MinHeight=22 };
        DockPanel.SetDock(text,Dock.Right);
        row.Children.Add(text);
        row.Children.Add(control);
        control.ValueChanged+=(_,_)=>{ use.IsChecked=true; Group.Values[key]=Value(); text.Text=Value()+suffix; };
    }

    private void Switch(string key,string title,bool fallback)
    {
        bool value=bool.TryParse(Initial(key),out var v)?v:fallback;
        var (row,use)=Choice(key,title,()=>value?"true":"false");
        var button=new Button { HorizontalAlignment=HorizontalAlignment.Right,Width=118,MinHeight=32,Padding=new Thickness(6,1,6,1) };
        AutomationProperties.SetName(button,title+" toggle");
        void Show() { button.Content=value?"ON":"OFF"; button.Background=ColorOf(value?"#397431":"#475561"); }
        Show();
        button.Click+=(_,_)=>{ value=!value; Show(); use.IsChecked=true; Group.Values[key]=value?"true":"false"; };
        row.Children.Add(button);
    }

    private void KeyFields()
    {
        var defaults=Tweaks.ProfileKeys(Current);

        foreach(var (action,title) in Tweaks.Bindings)
        {
            var selected=Initial(action)??defaults[action];
            string Label()=>selected=="unknown"?"Unbound":selected.Replace('.',' ').ToUpperInvariant();
            var (row,use)=Choice(action,title,()=>selected);
            var keycap=new Button { Content=Label(),MinHeight=34,Padding=new Thickness(5,1,5,1),
                Background=ColorOf("#435365"),ToolTip="Click, then press a key. Esc cancels." };

            AutomationProperties.SetName(keycap,title+" key");
            var list=new Button { Width=46,Margin=new Thickness(6,0,0,0),Height=34,Content="\u25BE",FontFamily=new FontFamily("Segoe UI Symbol"),
                Background=ColorOf("#324854"),ToolTip="Choose a keyboard or mouse button" };
            AutomationProperties.SetName(list,title+" choices");
            DockPanel.SetDock(list,Dock.Right);
            row.Children.Add(list);
            row.Children.Add(keycap);
            list.Click+=(_,_)=>{
                var menu=new ContextMenu { PlacementTarget=list, Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom };
                foreach(string key in Tweaks.Keys.Keys.OrderByDescending(k=>k.StartsWith("mouse.")).ThenBy(k=>k))
                {
                    var choice=new MenuItem { Header=key=="unknown"?"Unbound":key.Replace('.',' ').ToUpperInvariant(),IsChecked=key==selected };
                    choice.Click+=(_,_)=>Bind(key);
                    menu.Items.Add(choice);
                }
                menu.IsOpen=true;
            };
            bool listening=false;
            void Reset() { listening=false; keycap.Content=Label(); keycap.Background=ColorOf("#435365"); }
            void Bind(string key)
            {
                selected=key;
                use.IsChecked=true;
                Group.Values[action]=key;
                var conflict=Tweaks.Bindings.FirstOrDefault(o=>o.Key!=action && (Initial(o.Key)??defaults[o.Key])==key);
                Feedback.Text=conflict.Key!=null && key!="unknown"?"Also assigned to "+conflict.Value+".":"Save to keep your changes.";
                Reset();
            }
            keycap.Click+=(_,_)=>{
                keycap.Focus();
                listening=true;
                keycap.Background=ColorOf("#356B45");
                keycap.Content="Press a key…";
            };
            keycap.LostKeyboardFocus+=(_,_)=>Reset();
            keycap.PreviewKeyDown+=(_,e)=>{
                if (!listening) return;
                e.Handled=true;
                Key k=e.Key==Key.System?e.SystemKey:e.Key;
                if(k==Key.Escape) {Reset();return;}
                string name=k switch {
                    Key.LeftCtrl=>"left.control",Key.RightCtrl=>"right.control",Key.LeftShift=>"left.shift",
                    Key.RightShift=>"right.shift",Key.LeftAlt=>"left.alt",Key.RightAlt=>"right.alt",
                    Key.Back=>"backspace",Key.Return=>"enter",Key.OemQuestion=>"slash",Key.OemComma=>"comma",
                    Key.OemPeriod=>"period",Key.OemPlus=>"equal",Key.OemMinus=>"minus",Key.OemTilde=>"grave.accent",
                    Key.CapsLock=>"caps.lock", Key.Delete=>"unknown",
                    >=Key.D0 and <=Key.D9=>((int)k-(int)Key.D0).ToString(),_=>k.ToString().ToLowerInvariant()
                };
                if(Tweaks.Keys.ContainsKey(name)) Bind(name);
                else Feedback.Text="Choose a supported key or use the arrow for mouse buttons.";
            };
        }
    }

    private static TextBlock Text(string message)=>new() { Text=message,Foreground=Brushes.White,
        TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,4,6,4) };

    private CancellationTokenSource? previewRequest;
    private static (ImageSource Image,string Label) InstalledScene(Profile p,ContentKind kind,string name)
    {
        string cache=Tweaks.Default.PreviewFile(p,kind,name);
        if(new FileInfo(cache) is { Exists:true,LinkTarget:null,Length:>0 and <8388608 })
            return (ContentBrowser.DecodeScene(File.ReadAllBytes(cache)),"Creator screenshot · project preview");
        using var zip=System.IO.Compression.ZipFile.OpenRead(Path.Combine(PackCatalog.ContentDirectory(p,kind),name));
        foreach(string path in new[]{"preview.jpg","preview.png","screenshot.png","pack.png"})
        {
            if(zip.GetEntry(path) is not {Length:>0 and <8388608} entry) continue;
            using var input=entry.Open();
            byte[] bytes=new byte[entry.Length];
            input.ReadExactly(bytes);
            return (ContentBrowser.DecodeScene(bytes),path=="pack.png"?"Pack icon · no screenshot available":"Preview included in this pack");
        }
        throw new InvalidDataException();
    }

    private void Packs(ContentKind kind)
    {
        var p=Current;
        bool shader=kind==ContentKind.Shader;
        var current=shader?Group.Shader:Group.Texture;
        var installed=PackCatalog.InstalledContent(p,kind).Where(f=>f.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)).ToList();
        void Browse(ContentKind type,bool loader)
        {
            try {
                var file=browse(p,type,loader);
                if(!loader && file!=null && PackCatalog.InstalledContent(p,kind).Contains(file))
                    Select(Tweaks.Default.Remember(p,kind,file));
                RenderPage();
            } catch(Exception ex) { Feedback.Text=ex.Message; }
        }
        void Select(VisualPack? file)
        {
            if(shader) Group.Shader=file; else Group.Texture=file;
            Feedback.Text="Save to keep your changes.";
        }
        void ActionRow(string caption,string buttonText,Action click,string color)
        {
            var row=Row();
            var b=new Button { Content=buttonText,Background=ColorOf(color),MinWidth=120,VerticalAlignment=VerticalAlignment.Center };
            b.Click+=(_,_)=>{try {click();} catch(Exception ex){ Feedback.Text=ex.Message; }};
            DockPanel.SetDock(b,Dock.Right);
            row.Children.Add(b);
            row.Children.Add(Text(caption));
        }
        if(shader)
        {
            if(p.Loader is not ("Fabric" or "NeoForge" or "Forge") || p.Game=="1.12.2")
            {
                Fields.Children.Add(Text("No supported automatic shader loader for this instance. Shader settings stay untouched."));
                return;
            }
            var loader=Tweaks.ShaderLoader(p);
            if(loader==null)
            {
                var name=p.Loader=="Forge"?"Oculus":"Iris";
                ActionRow("Shader loader required. Review compatible files and dependencies before installing.","Find "+name,
                    ()=>Browse(ContentKind.Mod,true),"#76512C");
            }
            else Fields.Children.Add(Text(loader=="iris"?"Iris installed":"Oculus installed"));
        }
        ActionRow(shader?"Find shaders for "+p.Game:"Find texture packs for "+p.Game,shader?"Download shaders":"Download textures",
            ()=>Browse(kind,false),"#345F80");
        Fields.Children.Add(Text("Preview a pack before choosing Use. Save tweaks to apply your selection."));
        var viewer=new StackPanel();
        Fields.Children.Add(viewer);
        if(installed.Count>0)
        {
            var picker=new ComboBox { Height=38,Margin=new Thickness(0,0,0,6) };
            AutomationProperties.SetName(picker,shader?"Shader preview":"Texture preview");
            foreach(var file in installed) picker.Items.Add(file);
            var picture=new Image { Height=152,Stretch=Stretch.Uniform,Visibility=Visibility.Collapsed };
            var status=Text("");
            var use=new Button { Content="Use",MinWidth=96,Background=ColorOf("#397348"),Margin=new Thickness(8,0,0,6) };
            var bar=new DockPanel();
            DockPanel.SetDock(use,Dock.Right);
            bar.Children.Add(use);
            bar.Children.Add(picker);
            viewer.Children.Add(bar);
            var enlarge=new Button { Content="Enlarge",Background=ColorOf("#294458"),FontSize=12,
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,
                Padding=new Thickness(8,2,8,2),MinHeight=30,Margin=new Thickness(6),Visibility=Visibility.Collapsed };
            enlarge.Click+=(_,_)=>{
                if(picture.Source==null) return;
                var panel=new DockPanel { Margin=new Thickness(10) };
                var done=new Button { Content="Done",IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right };
                DockPanel.SetDock(done,Dock.Bottom);
                panel.Children.Add(done);
                panel.Children.Add(new Image { Source=picture.Source,Stretch=Stretch.Uniform,Margin=new Thickness(0,0,0,8) });
                new Window { Owner=Window.GetWindow(this),Content=panel,Title=picker.Text+" • "+status.Text,
                    Background=ColorOf("#101A22"),WindowStartupLocation=WindowStartupLocation.CenterOwner,
                    Width=Math.Min(SystemParameters.WorkArea.Width-24,1250),Height=Math.Min(SystemParameters.WorkArea.Height-24,800) }.ShowDialog();
            };
            var frame=new Grid { Background=ColorOf("#101A22"),Children={picture,enlarge} };
            viewer.Children.Add(frame);
            viewer.Children.Add(status);
            picker.SelectionChanged+=async (_,_)=>{
                if(picker.SelectedItem is not string name) return;
                previewRequest?.Cancel();
                previewRequest=new();
                var token=previewRequest.Token;
                picture.Source=null;
                picture.Visibility=enlarge.Visibility=Visibility.Collapsed;
                status.Text="Loading preview…";
                use.Content=current?.Name==name?"Selected":"Use";
                try
                {
                    var sample=await Task.Run(()=>InstalledScene(p,kind,name),token);
                    if(token.IsCancellationRequested) return;
                    picture.Source=sample.Image;
                    picture.Visibility=enlarge.Visibility=Visibility.Visible;
                    status.Text=sample.Label;
                }
                catch(Exception) { if(!token.IsCancellationRequested) status.Text="No local preview. Browse downloads for creator screenshots."; }
            };
            use.Click+=(_,_)=>{
                try { Select(Tweaks.Default.Remember(p,kind,(string)picker.SelectedItem)); RenderPage(); }
                catch(Exception ex) { Feedback.Text=ex.Message; }
            };
            picker.SelectedIndex=Math.Max(0,installed.IndexOf(current?.Name??""));
        }
        void PackRow(string name,bool active,Func<VisualPack?> choose)
        {
            var row=Row();
            row.Children.Add(PixelArt.MenuIcon(shader?"shader":"texture",28));
            var button=new Button { Content=active?"Selected":"Use",MinWidth=106,
                Background=ColorOf(active?"#397348":"#425569"),VerticalAlignment=VerticalAlignment.Center };
            AutomationProperties.SetName(button,(active?"Selected ":"Use ")+name);
            button.Click+=(_,_)=>{
                try { Select(choose()); RenderPage(); }
                catch(Exception ex) { Feedback.Text=ex.Message; }
            };
            DockPanel.SetDock(button,Dock.Right);
            row.Children.Add(button);
            row.Children.Add(Text(name));
        }
        PackRow(shader && Scope.SelectedIndex==1?"Use shared shader":"Keep in-game choice",current==null,()=>null);
        PackRow(shader?"Shaders off":"Default textures",current?.Name=="",()=>new VisualPack("",""));
        if(current is {Name.Length:>0} && !installed.Contains(current.Name))
            PackRow(current.Name+" (cached)",true,()=>current);

    }

    private async void SaveClick(object sender,RoutedEventArgs e)
    {
        var p=Current;
        preset.Enabled=Auto.IsChecked==true;
        IsEnabled=false;
        try
        {
            var result=await Task.Run(()=>{
                Tweaks.Default.Save(preset);
                return preset.Enabled?Tweaks.Default.Apply(p):"Preset saved. Automatic application is off.";
            });
            Feedback.Text=result;
        }
        catch(Exception ex) { Feedback.Text="Check Tweaks. "+ex.Message; }
        finally { IsEnabled=true; }
    }
}
