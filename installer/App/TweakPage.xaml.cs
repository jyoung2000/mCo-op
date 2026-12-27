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
            var page=new TweakPage(profiles,CloseTweaks,(targets,kind,loader)=>{
                var profile=targets[0];
                var browser=new ContentBrowser(profile,Roots,kind,loader) { PackTargets=targets };
                var window=Dialog("MCo-op  •  "+profile.Name,browser,985,795);
                window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width-16);
                window.MinWidth=760;
                window.ShowDialog();
                return browser.InstalledPacks;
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
    private readonly Func<Profile[],ContentKind,bool,Dictionary<Profile,string>> browse;
    private readonly TweakPreset preset=Tweaks.Default.Load();
    private string tab="settings";
    private bool ready,updating;
    private Profile Current=>profiles[Targets.SelectedIndex];
    private readonly HashSet<string> games=new();
    private bool IsShared=>Shared.IsChecked==true && tab!="texture";
    private Profile[] TargetsForEdit()=>profiles.Prepend(Current).Where(p=>games.Contains(p.Game)).DistinctBy(p=>p.Game).ToArray();
    private TweakSet[] Groups=>IsShared?[preset.Shared]:TargetsForEdit().Select(p=>preset.For(p.Game)).ToArray();
    private TweakSet Group=>Groups.First();
    private void SetValue(string key,string? value)
    {
        foreach(var group in Groups)
            if(value==null) group.Values.Remove(key); else group.Values[key]=value;
    }
    private static Brush ColorOf(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    public TweakPage(Profile[] profiles,Action close,Func<Profile[],ContentKind,bool,Dictionary<Profile,string>> browse)
    {
        this.profiles=profiles;
        this.close=close;
        this.browse=browse;
        InitializeComponent();
        foreach(var b in new[]{ClientHud,Settings,Binds,Shaders,Textures})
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
            Content=$"{p.Name}  •  Minecraft {p.Game}  •  {p.Loader}", ToolTip=p.Folder });
        Auto.IsChecked=preset.Enabled;
        Targets.SelectedIndex=0;
        games.Add(Current.Game);
        foreach(var game in profiles.Select(p=>p.Game).Distinct())
        {
            var box=MainWindow.VersionCheck(game,"Minecraft "+game,false);
            box.Tag=game;
            void ToggleGame(object sender,RoutedEventArgs args)
            {
                if(updating) return;
                updating=true;
                if(IsShared) games.Clear();
                Shared.IsChecked=false;
                updating=false;
                if(box.IsChecked==true) games.Add(game); else games.Remove(game);
                RenderPage();
            }
            box.Checked+=ToggleGame;
            box.Unchecked+=ToggleGame;
            Games.Children.Add(box);
        }
        ready=true;
        RenderPage();
    }

    private void Back(object sender,RoutedEventArgs e)=>close();
    private void ChangeTarget(object sender,SelectionChangedEventArgs e)
    {
        if(!ready) return;
        games.Clear();
        games.Add(Current.Game);
        RenderPage();
    }
    private void SharedClick(object sender,RoutedEventArgs e)
    {
        if(!ready || updating) return;
        if(games.Count==0) games.Add(Current.Game);
        RenderPage();
    }
    private void Tab(object sender,RoutedEventArgs e)
    {
        tab=(string)((Button)sender).Tag;
        RenderPage();
    }

    private void RenderPage()
    {
        previewRequest?.Cancel();
        Fields.Children.Clear();
        Scroll.ScrollToHome();
        var p=Current;
        SettingBar.Visibility=tab=="settings"?Visibility.Visible:Visibility.Collapsed;
        Shared.Visibility=tab=="texture"?Visibility.Collapsed:Visibility.Visible;
        updating=true;
        foreach(CheckBox box in Games.Children)
        {
            box.IsChecked=!IsShared && games.Contains((string)box.Tag);
            box.Foreground=box.IsChecked==true?Brushes.LightGreen:Brushes.White;
        }
        updating=false;
        ScopeNote.Text=IsShared?"Shared unless a version overrides it. Check versions to edit them separately."
            : games.Count==0?"Check a Minecraft version to edit.":games.Count==1?"Editing Minecraft "+games.First():$"Editing {games.Count} versions together.";
        foreach(var item in new[]{ClientHud,Settings,Binds,Shaders,Textures})
            item.Background=ColorOf((string)item.Tag==tab?"#37744B":"#35464E");
        Heading.Text=tab switch { "keys"=>"Keybinds", "shader"=>"Shaders", "texture"=>"Texture packs", _=>"Game settings" };
        SaveBar.Visibility=tab=="hud"?Visibility.Collapsed:Visibility.Visible;
        if(tab=="hud")
        {
            HudGuide();
            return;
        }
        if(!IsShared && games.Count==0)
        {
            Hint.Text="Check one or more Minecraft versions in the sidebar.";
            return;
        }
        Hint.Text=tab switch {
            "keys"=>"Pick a key or mouse button. Unchecked actions keep their current binding.",
            "shader"=>"Share a shader ZIP across supported loaders or override it for this version.",
            "texture"=>"Select a release for each checked Minecraft version. Built-in packs stay enabled.",
            _=>"Select the settings you want the launcher to manage."
        };
        Art.Source=PixelArt.Panorama(Heading.Text);
        Emblem.Source=PixelArt.Glyph(tab);
        try
        {
            if(tab=="settings")
            {
                profileSettings=Tweaks.ProfileSettings(IsShared?Current:TargetsForEdit()[0]);
                RenderSettings();
            }
            else if(tab=="keys") KeyFields();
            else Packs(tab=="shader"?ContentKind.Shader:ContentKind.ResourcePack);
        }
        catch(Exception ex) { Feedback.Text=ex.Message; }
    }

    private void HudGuide()
    {
        Heading.Text="Client HUD  •  Java 26.3";
        Art.Source=PixelArt.Panorama("Client HUD");
        Emblem.Source=PixelArt.Glyph("hud");
        Hint.Text=Current.Game=="26.3" && Current.Loader is "Fabric" or "NeoForge"
            ?"Open a world with MCo-op 0.1.8 and press F7 to edit your HUD."
            :"Choose Minecraft 26.3 with Fabric or NeoForge to use these features.";
        ScopeNote.Text="The in-game editor applies changes for this session.";
        void Guide(string icon,string title,string detail)
        {
            var row=Row();
            row.Children.Add(PixelArt.MenuIcon(icon,32));
            var column=new StackPanel();
            var label=Text(title);
            label.Foreground=Brushes.LightGreen;
            label.FontWeight=FontWeights.Bold;
            column.Children.Add(label);
            column.Children.Add(Text(detail));
            row.Children.Add(column);
        }
        Guide("hud","F7   •   Edit in game","Switch widgets on, drag them into place and press F7 to apply. Use Dock high or Dock low to move the toolbar. Escape cancels.");
        Guide("maxFps","Widgets   •   Live stats","FPS, coordinates, direction, ping, armor and a clock. Server restrictions on coordinates still apply.");
        Guide("keys","Keystrokes   •   Clicks per second","Show movement, jump, attack and use with your current bindings. Clicks/s tracks the left and right mouse buttons separately.");
        Guide("fov","Style   •   Zoom and layout","Choose a scale, accent and background. Enable 2×, 4× or 8× zoom. Hold Z to zoom or choose an unused letter.");
        Guide("mouseSensitivity","Aim   •   Custom crosshair","Pick a plus, dot, ring or corners. Adjust radius, gap, outline and color while previewing the result in your world.");
    }

    private string category="Basics";
    private void FilterSettings(object sender,TextChangedEventArgs e)
    {
        if(!ready || tab!="settings" || (!IsShared && games.Count==0)) return;
        Fields.Children.Clear();
        Scroll.ScrollToHome();
        RenderSettings();
    }
    private void ClearSettings(object sender,RoutedEventArgs e)=>SettingQuery.Clear();

    private void RenderSettings()
    {
        string query=SettingQuery.Text.Trim();
        bool Matches(string section,string label)=>query.Length==0?category==section:
            (section+" "+label).Contains(query,StringComparison.OrdinalIgnoreCase);
        var available=GameSetting.Extra.Values.Where(s=>IsShared || games.Any(s.Supports)).ToArray();
        var sections=available.Select(s=>s.Section).Distinct().Prepend("Basics").ToArray();
        if(!sections.Contains(category)) category="Basics";
        Categories.Children.Clear();
        foreach(string section in sections)
        {
            var button=new Button { Content=section,Padding=new Thickness(10,2,10,2),FontSize=13,
                MinHeight=32,Margin=new Thickness(0,0,5,3),
                Background=ColorOf(query.Length==0 && category==section?"#37744B":"#35464E") };
            button.Click+=(_,_)=>{
                category=section;
                if(SettingQuery.Text.Length>0) SettingQuery.Clear();
                else RenderPage();
            };
            Categories.Children.Add(button);
        }
        Hint.Text=$"{9+available.Length} settings  •  Search all categories. Only checked options apply to compatible versions.";
        if(Matches("Basics","Display mode Windowed Borderless Fullscreen Exclusive")) DisplaySelector();
        if(Matches("Basics","Field of view")) SliderField("fov","Field of view",30,110,70,1,"°");
        if(Matches("Basics","Mouse sensitivity")) SliderField("mouseSensitivity","Mouse sensitivity",0,100,50,1,"%");
        if(Matches("Basics","Render distance")) SliderField("renderDistance","Render distance",2,32,12,1," chunks");
        if(Matches("Basics","Frame limit")) SliderField("maxFps","Frame limit",10,260,120,10," FPS");
        if(Matches("Basics","Brightness")) SliderField("gamma","Brightness",0,100,50,1,"%");
        if(Matches("Basics","Auto-jump")) Switch("autoJump","Auto-jump",false);
        if(Matches("Basics","View bobbing")) Switch("bobView","View bobbing",true);
        if(Matches("Basics","Vertical sync")) Switch("enableVsync","Vertical sync",true);
        foreach(var item in available)
        {
            if(!Matches(item.Section,item.Title)) continue;
            if(item.Max==0) Switch(item.Key,item.Title,item.Default==1);
            else SliderField(item.Key,item.Title,item.Min,item.Max,item.Default,1,item.Percent?"%":"");
        }
        if(Fields.Children.Count==0) Fields.Children.Add(Text("No matching tweaks. Try another name or clear the search."));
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
        var groups=Groups;
        var row=Row();
        if(tab=="settings")
        {
            var icon=GameSetting.Extra.GetValueOrDefault(key)?.Section switch {
                "Controls"=>"keys","Sound"=>"sound","Video"=>"maxFps","Skin"=>"person","HUD"=>"fov","Chat"=>"chat",_=>key
            };
            row.Children.Add(PixelArt.MenuIcon(icon,22));
        }
        var use=new CheckBox { Content=title,Foreground=Brushes.White,IsChecked=groups.All(g=>g.Values.ContainsKey(key))?true:groups.Any(g=>g.Values.ContainsKey(key))?null:false,
            VerticalAlignment=VerticalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center,
            Width=184,FontWeight=FontWeights.SemiBold, ToolTip="Manage "+title };
        use.Checked+=(_,_)=>SetValue(key,value());
        use.Unchecked+=(_,_)=>SetValue(key,null);
        row.Children.Add(use);
        return (row,use);
    }
    private Dictionary<string,string> profileSettings=new();
    private string? Initial(string key)=>Group.Values.GetValueOrDefault(key)??preset.Shared.Values.GetValueOrDefault(key)
        ??profileSettings.GetValueOrDefault(key);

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
        control.ValueChanged+=(_,_)=>{ use.IsChecked=true; SetValue(key,Value()); text.Text=Value()+suffix; };
    }

    private void DisplaySelector()
    {
        const string key="fullscreenModeEnabled";
        var profile=IsShared?Current:TargetsForEdit()[0];
        string selected=Tweaks.DisplayChoice(Initial(key),profile.Game,profileSettings.GetValueOrDefault("exclusiveFullscreen")=="true");
        var (row,use)=Choice(key,"Display mode",()=>selected);
        var picker=new ComboBox { MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center };
        AutomationProperties.SetName(picker,"Display mode selector");
        foreach(var (id,title) in new[]{("windowed","Windowed"),("borderless","Borderless fullscreen"),("exclusive","Exclusive fullscreen")})
        {
            var item=new ComboBoxItem { Content=title,Tag=id };
            picker.Items.Add(item);
            if(id==selected) picker.SelectedItem=item;
        }
        const string note="On older versions, launch through MCo-op and keep it open until the game window appears.";
        picker.ToolTip=note;
        picker.SelectionChanged+=(_,_)=>{
            if(picker.SelectedItem is not ComboBoxItem item) return;
            selected=(string)item.Tag;
            use.IsChecked=true;
            SetValue(key,selected);
            if(selected=="borderless") Feedback.Text=note;
        };
        row.Children.Add(picker);
    }

    private void Switch(string key,string title,bool fallback)
    {
        bool value=bool.TryParse(Initial(key),out var v)?v:fallback;
        var (row,use)=Choice(key,title,()=>value?"true":"false");
        var button=new Button { HorizontalAlignment=HorizontalAlignment.Right,Width=118,MinHeight=32,Padding=new Thickness(6,1,6,1) };
        AutomationProperties.SetName(button,title+" toggle");
        void Show() { button.Content=value?"ON":"OFF"; button.Background=ColorOf(value?"#397431":"#475561"); }
        Show();
        button.Click+=(_,_)=>{ value=!value; Show(); use.IsChecked=true; SetValue(key,value?"true":"false"); };
        row.Children.Add(button);
    }

    private void KeyFields()
    {
        var defaults=Tweaks.ProfileKeys(IsShared?Current:TargetsForEdit()[0]);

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
                SetValue(action,key);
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
        bool shader=kind==ContentKind.Shader;
        var targets=IsShared?new[]{Current}:TargetsForEdit();
        if(shader) targets=targets.Where(t=>t.Game!="1.12.2" && t.Loader is "Fabric" or "NeoForge" or "Forge").ToArray();
        if(targets.Length==0)
        {
            Fields.Children.Add(Text("No supported shader loader for the checked versions."));
            return;
        }
        var p=targets[0];
        var primary=IsShared?preset.Shared:preset.For(p.Game);
        var current=shader?primary.Shader:primary.Texture;
        bool same=IsShared || targets.All(t=>(shader?preset.For(t.Game).Shader:preset.For(t.Game).Texture)==current);
        if(!IsShared && targets.Length<games.Count)
            Fields.Children.Add(Text("Unsupported shader versions are excluded."));
        if(targets.Length>1) Fields.Children.Add(Text("Minecraft "+string.Join("  •  ",targets.Select(t=>t.Game))+"   /   Review each compatible release before installation."));
        var installed=PackCatalog.InstalledContent(p,kind).Where(f=>f.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)).ToList();
        void Browse(ContentKind type,Profile? loaderTarget=null)
        {
            try {
                var files=browse(loaderTarget==null?targets:[loaderTarget],type,loaderTarget!=null);
                if(loaderTarget==null && files.Count>0)
                {
                    foreach(var (target,name) in files)
                    {
                        var file=Tweaks.Default.Remember(target,kind,name);
                        var group=IsShared?preset.Shared:preset.For(target.Game);
                        if(shader) group.Shader=file; else group.Texture=file;
                    }
                    Feedback.Text="Downloaded for "+files.Count+" version(s). Save tweaks to keep the selection.";
                }
                RenderPage();
            } catch(Exception ex) { Feedback.Text=ex.Message; }
        }
        void Select(VisualPack? file)
        {
            foreach(var target in targets)
            {
                var group=IsShared?preset.Shared:preset.For(target.Game);
                if(shader) group.Shader=file; else group.Texture=file;
            }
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
            foreach(var target in targets)
            {
                var name=target.Loader=="Forge"?"Oculus":"Iris";
                var label=targets.Length>1?$"Minecraft {target.Game} • {target.Name}  /  ":"";
                if(Tweaks.ShaderLoader(target)==null)
                    ActionRow(label+"Shader loader required. Review files and dependencies before installing.","Find "+name,
                        ()=>Browse(ContentKind.Mod,target),"#76512C");
                else Fields.Children.Add(Text(label+name+" installed"));
            }
        }
        ActionRow((shader?"Shaders":"Texture packs")+" for Minecraft "+string.Join(", ",targets.Select(t=>t.Game)),shader?"Download shaders":"Download textures",
            ()=>Browse(kind),"#345F80");
        if(targets.Length>1)
        {
            foreach(var target in targets)
            {
                var group=preset.For(target.Game);
                var pack=shader?group.Shader:group.Texture;
                Fields.Children.Add(Text($"Minecraft {target.Game}  •  {target.Name}  /  "+(pack==null?"Inherited or in-game choice":pack.Name==""?"Default":pack.Name)));
            }
            Fields.Children.Add(Text("Check a single version to preview and use its local ZIP files."));
            installed.Clear();
        }
        else if(installed.Count>0) Fields.Children.Add(Text((shader?"Shader file":"Texture pack file")+"   •   Minecraft "+p.Game+"   /   "+p.Name));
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
        PackRow(shader && !IsShared?"Use shared shader":"Keep in-game choice",same && current==null,()=>null);
        PackRow(shader?"Shaders off":"Default textures",same && current?.Name=="",()=>new VisualPack("",""));
        if(targets.Length==1 && current is {Name.Length:>0} && !installed.Contains(current.Name))
            PackRow(current.Name+" (cached)",true,()=>current);

    }

    private async void SaveClick(object sender,RoutedEventArgs e)
    {
        var apply=IsShared?new[]{Current}:TargetsForEdit();
        preset.Enabled=Auto.IsChecked==true;
        IsEnabled=false;
        try
        {
            var result=await Task.Run(()=>{
                Tweaks.Default.Save(preset);
                if(!preset.Enabled) return "Preset saved. Automatic application is off.";
                if(apply.Length==0) return "Preset saved.";
                if(apply.Length==1) return Tweaks.Default.Apply(apply[0]);
                var issues=new List<string>();
                foreach(var target in apply)
                {
                    try
                    {
                        Tweaks.Default.Apply(target,out var warning);
                        if(warning!=null) issues.Add(target.Game+"  "+warning);
                    }
                    catch(Exception ex) { issues.Add(target.Game+"  "+ex.Message); }
                }
                return issues.Count==0?$"Preset saved for {apply.Length} Minecraft versions.":"Preset saved. Check "+string.Join(" • ",issues);
            });
            Feedback.Text=result;
        }
        catch(Exception ex) { Feedback.Text="Check Tweaks. "+ex.Message; }
        finally { IsEnabled=true; }
    }
}
