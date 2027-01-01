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
        Grid.SetRow(TweakMenu,1);
        Grid.SetRowSpan(TweakMenu,1);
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
            var page=new TweakPage(profiles,Roots,CloseTweaks,(targets,kind,loader,project)=>{
                var profile=targets[0];
                var browser=new ContentBrowser(profile,Roots,kind,loader,project) { PackTargets=targets };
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
    private readonly Func<Profile[],ContentKind,bool,ClientAddon?,Dictionary<Profile,string>> browse;
    private readonly TweakPreset preset=Tweaks.Default.Load();
    private string tab="settings";
    private bool ready,updating;
    private Profile reference;
    private readonly List<Profile> hudTargets=new();
    private Profile Current=>tab=="hud" && hudTargets.Count>0 ? hudTargets[0] : reference;
    private static bool SupportsHud(Profile p)=>p.Game=="26.3" && p.Loader is "Fabric" or "NeoForge";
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
    private readonly string[] scanRoots;
    public TweakPage(Profile[] profiles,string[] roots,Action close,Func<Profile[],ContentKind,bool,ClientAddon?,Dictionary<Profile,string>> browse)
    {
        scanRoots=roots;
        this.profiles=profiles;
        this.close=close;
        this.browse=browse;
        InitializeComponent();
        Unloaded+=(_,_)=>{previewRequest?.Cancel();StopDemo();};
        foreach(var b in new[]{ClientHud,Addons,Settings,Binds,Shaders,Textures})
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
        reference=profiles[0];
        var first=profiles.FirstOrDefault(SupportsHud);
        if(first!=null) hudTargets.Add(first);
        foreach(var p in profiles)
        {
            var label=$"{p.Name}  •  Minecraft {p.Game}  •  {p.Loader}";
            var box=MainWindow.VersionCheck(label,label,false);
            box.Tag=p;
            box.ToolTip=p.Folder;
            box.Margin=new Thickness(0,0,4,4);
            box.Checked+=ChangeTarget;
            box.Unchecked+=ChangeTarget;
            Targets.Children.Add(box);
        }
        Auto.IsChecked=preset.Enabled;
        AutoKeys.IsChecked=preset.AutoKeys;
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

    private void ShowScope(object sender,RoutedEventArgs e)=>ScopePopup.Visibility=Visibility.Visible;
    private void CloseScope(object sender,RoutedEventArgs e)=>ScopePopup.Visibility=Visibility.Collapsed;
    private void DismissScope(object sender,MouseButtonEventArgs e)=>CloseScope(sender,e);
    private void Back(object sender,RoutedEventArgs e)=>close();
    private void ChangeTarget(object sender,RoutedEventArgs e)
    {
        if(!ready || updating) return;
        var box=(CheckBox)sender;
        var profile=(Profile)box.Tag;
        if(tab=="hud")
        {
            if(box.IsChecked==true) hudTargets.Add(profile);
            else hudTargets.Remove(profile);
        }
        else if(box.IsChecked==true)
        {
            reference=profile;
            games.Clear();
            games.Add(profile.Game);
            if(SupportsHud(profile))
            {
                hudTargets.Clear();
                hudTargets.Add(profile);
            }
        }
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
        SamplePanel.Tag=null;
        Fields.Children.Clear();
        PageBanner.Visibility=Visibility.Visible;
        Fields.Margin=new Thickness(0,0,5,6);
        Scroll.ScrollToHome();
        var p=Current;
        if(Window.GetWindow(this) is MainWindow window)
        {
            bool roomy=tab is "hud" or "mods";
            Grid.SetRow(window.TweakMenu,roomy?0:1);
            Grid.SetRowSpan(window.TweakMenu,roomy?3:1);
        }
        Save.IsEnabled=true;
        StopDemo();
        SamplePanel.Children.Clear();
        VersionLabel.Visibility=tab is "hud" or "mods"?Visibility.Collapsed:Visibility.Visible;
        string scope=tab is "hud" or "mods"?"This instance":IsShared?"Shared defaults":games.Count==0?"Choose versions":string.Join(" + ",games);
        if(tab=="hud") scope=hudTargets.Count>1?$"{hudTargets.Count} instances":"This instance";
        ScopeSummary.Text=$"Apply to   •   {scope}   /   {p.Name}  ·  {p.Game} {p.Loader}";
        if(tab=="hud" && hudTargets.Count==0) ScopeSummary.Text="Apply to   •   Choose HUD instances";
        Scope.ToolTip=ScopeSummary.Text;
        SettingBar.Visibility=tab=="settings"?Visibility.Visible:Visibility.Collapsed;
        Shared.Visibility=tab=="texture"?Visibility.Collapsed:Visibility.Visible;
        updating=true;
        InstanceLabel.Text=tab=="hud"?"HUD INSTANCES  •  "+hudTargets.Count+" SELECTED":"REFERENCE INSTANCE";
        foreach(CheckBox box in Targets.Children)
        {
            var target=(Profile)box.Tag;
            box.Visibility=tab=="hud" && !SupportsHud(target)?Visibility.Collapsed:Visibility.Visible;
            box.IsChecked=tab=="hud"?hudTargets.Contains(target):target==reference;
            box.Foreground=box.IsChecked==true?Brushes.LightGreen:Brushes.White;
        }
        foreach(CheckBox box in Games.Children)
        {
            box.IsChecked=!IsShared && games.Contains((string)box.Tag);
            box.Foreground=box.IsChecked==true?Brushes.LightGreen:Brushes.White;
        }
        updating=false;
        ScopeNote.Text=IsShared?"Shared unless a version overrides it. Check versions to edit them separately."
            : games.Count==0?"Check a Minecraft version to edit.":games.Count==1?"Editing Minecraft "+games.First():$"Editing {games.Count} versions together.";
        foreach(var item in new[]{ClientHud,Addons,Settings,Binds,Shaders,Textures})
            item.Background=ColorOf((string)item.Tag==tab?"#37744B":"#35464E");
        Heading.Text=tab switch { "keys"=>"Keybinds", "shader"=>"Shaders", "texture"=>"Texture packs", _=>"Game settings" };
        AutoKeys.Visibility=tab=="keys"?Visibility.Visible:Visibility.Collapsed;
        Auto.Visibility=tab is "keys" or "hud" or "mods"?Visibility.Collapsed:Visibility.Visible;
        Save.Content=tab=="hud"?"Save HUD":tab=="keys"?"Save keybinds":"Save tweaks";
        Games.Visibility=tab is "hud" or "mods"?Visibility.Collapsed:Visibility.Visible;
        if(tab is "hud" or "mods") Shared.Visibility=Visibility.Collapsed;
        Feedback.Text=tab switch {
            "hud"=>"Preview uses sample stats. Save with Minecraft closed. Requires MCo-op 0.1.11.",
            "keys"=>"Checked keys apply independently of game settings.",
            "settings"=>"ON and OFF show the value. Reset removes your override.",
            _=>"Choose a pack, then save to keep your selection."
        };
        Save.Visibility=tab=="mods"?Visibility.Collapsed:Visibility.Visible;
        if(tab=="mods")
        {
            ModLibrary();
            return;
        }
        if(tab=="hud")
        {
            HudEditor();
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
                sources=(IsShared?[Current]:TargetsForEdit()).Select(t=>(t,Tweaks.ProfileSettings(t))).ToArray();
                profileSettings=sources[0].Values;
                RenderSettings();
            }
            else if(tab=="keys")
            {
                StartDemo(SamplePanel,"toggleSprint","Keybinds in game",104);
                Hint.Text="Choose a key or mouse button. Checked actions apply automatically unless paused.";
                KeyFields();
            }
            else Packs(tab=="shader"?ContentKind.Shader:ContentKind.ResourcePack);
        }
        catch(Exception ex) { Feedback.Text=ex.Message; }
    }

    private string category="Basics";
    private int categoryWheel;
    private void CycleCategory(object sender,MouseWheelEventArgs e)
    {
        e.Handled=true;
        if(Math.Sign(e.Delta)!=Math.Sign(categoryWheel)) categoryWheel=0;
        categoryWheel+=e.Delta;
        int steps=categoryWheel/Mouse.MouseWheelDeltaForOneLine;
        categoryWheel%=Mouse.MouseWheelDeltaForOneLine;
        if(steps!=0) MoveCategory(-steps,false);
    }
    private void CategoryKey(object sender,KeyEventArgs e)
    {
        if(e.Key is not (Key.Left or Key.Right)) return;
        e.Handled=true;
        MoveCategory(e.Key==Key.Right?1:-1,true);
    }
    private void MoveCategory(int steps,bool focus)
    {
        var buttons=Categories.Children.OfType<Button>().ToArray();
        if(buttons.Length==0 || SettingQuery.Text.Trim().Length!=0) return;
        int current=Array.FindIndex(buttons,b=>Equals(b.Content,category));
        int next=((current+steps)%buttons.Length+buttons.Length)%buttons.Length;
        category=(string)buttons[next].Content;
        RenderPage();
        if(focus) Categories.Children[next].Focus();
    }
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
        StopDemo();
        SamplePanel.Children.Clear();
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
        Hint.Text=$"{9+available.Length} settings  •  Point to a setting for a demo. Save to keep changes.";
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
        if(Fields.Children.Count==0) {
            SamplePanel.Tag=null;
            Fields.Children.Add(Text("No matching tweaks. Try another name or clear the search."));
        }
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
            PreviewButton(row,key,title);
        }
        var use=new CheckBox { Content=title,Foreground=Brushes.White,IsChecked=groups.All(g=>g.Values.ContainsKey(key))?true:groups.Any(g=>g.Values.ContainsKey(key))?null:false,
            VerticalAlignment=VerticalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center,
            Width=tab=="settings"?160:184,FontWeight=FontWeights.SemiBold, ToolTip="Manage "+title };
        use.Checked+=(_,_)=>SetValue(key,value());
        use.Unchecked+=(_,_)=>SetValue(key,null);
        row.Children.Add(use);
        return (row,use);
    }
    private (Profile Profile,Dictionary<string,string> Values)[] sources=[];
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
        var text=new TextBlock { Text=Value()+suffix,Width=75,TextAlignment=TextAlignment.Right,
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
        var row=Row();
        PreviewButton(row,key,title);
        var use=new CheckBox { Content=title,Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,
            VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center };
        var reset=new Button { Content="Reset",MinWidth=66,MinHeight=32,Padding=new Thickness(4,1,4,1),
            Margin=new Thickness(4,0,8,0),Background=ColorOf("#384B58"),ToolTip="Remove this override and inherit the saved value" };
        var button=new Button { Width=90,MinHeight=36,Padding=new Thickness(4,1,4,1) };
        AutomationProperties.SetName(reset,"Reset "+title);
        AutomationProperties.SetName(button,title+" toggle");
        DockPanel.SetDock(button,Dock.Right);
        DockPanel.SetDock(reset,Dock.Right);
        row.Children.Add(button);
        row.Children.Add(reset);
        row.Children.Add(use);
        bool refreshing=false;
        void Show()
        {
            var values=sources.Where(s=>IsShared || !GameSetting.Extra.TryGetValue(key,out var setting) || setting.Supports(s.Profile.Game))
                .Select(s=> (IsShared?null:preset.For(s.Profile.Game).Values.GetValueOrDefault(key))
                    ??preset.Shared.Values.GetValueOrDefault(key)??s.Values.GetValueOrDefault(key)??(fallback?"true":"false")).Distinct().ToArray();
            bool? value=values.Length==1?values[0]=="true":null;
            refreshing=true;
            use.IsChecked=value;
            refreshing=false;
            button.Content=value switch {true=>"ON",false=>"OFF",null=>"Mixed"};
            button.Background=ColorOf(value switch {true=>"#397431",false=>"#475561",null=>"#755029"});
            reset.Visibility=Groups.Any(g=>g.Values.ContainsKey(key))?Visibility.Visible:Visibility.Collapsed;
        }
        void Set(bool value) { SetValue(key,value?"true":"false"); Show(); }
        use.Checked+=(_,_)=>{ if(!refreshing) Set(true); };
        use.Unchecked+=(_,_)=>{ if(!refreshing) Set(false); };
        button.Click+=(_,_)=>Set(use.IsChecked!=true);
        reset.Click+=(_,_)=>{SetValue(key,null);Show();};
        Show();
    }

    private void KeyFields()
    {
        profileSettings.Clear();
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
    private static (ImageSource? Image,string Label) InstalledScene(Profile p,ContentKind kind,string name)
    {
        string cache=Tweaks.Default.PreviewFile(p,kind,name);
        // Only label the recorded shader footage as a match for the exact ZIP used to capture it.
        if(kind==ContentKind.Shader && Path.GetFileNameWithoutExtension(cache)=="f40440916515ce17ce51f86a974b3fcbf40b29a776138ab2d31d3a2a6cc5a928")
            return (null,"Complementary Reimagined r5.10.1");
        if(new FileInfo(cache) is { Exists:true,LinkTarget:null,Length:>0 and <8388608 })
            return (ContentBrowser.DecodeScene(File.ReadAllBytes(cache)),"Creator screenshot · project preview");
        using var zip=System.IO.Compression.ZipFile.OpenRead(Path.Combine(PackCatalog.ContentDirectory(p,kind),name));
        foreach(string path in new[]{"preview.jpg","preview.png","screenshot.png","screenshot.jpg","screenshots/preview.png","pack.png"})
        {
            if(path=="pack.png" && kind==ContentKind.ResourcePack && TextureSamples(zip) is {} blocks)
                return (blocks,"Block textures from this ZIP");
            if(zip.GetEntry(path) is not {Length:>0 and <8388608} entry) continue;
            using var input=entry.Open();
            byte[] bytes=new byte[entry.Length];
            input.ReadExactly(bytes);
            try { return (ContentBrowser.DecodeScene(bytes),path=="pack.png"?"Pack icon · no screenshot available":"Preview included in this pack"); }
            catch(Exception e) when(e is InvalidDataException or NotSupportedException or FileFormatException or IOException) { continue; }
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
                var files=browse(loaderTarget==null?targets:[loaderTarget],type,loaderTarget!=null,null);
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
        var examplePanel=new StackPanel {Visibility=Visibility.Collapsed};
        void Example()
        {
            if(examplePanel.Children.Count==0)
                StartDemo(examplePanel,shader?"shader":"texture",shader?"Shader demo":"Default textures",156);
            examplePanel.Visibility=Visibility.Visible;
        }
        if(installed.Count==0) Example();
        Fields.Children.Insert(0,examplePanel);
        var viewer=new StackPanel();
        Fields.Children.Insert(1,viewer);
        if(installed.Count>0)
        {
            var picker=new ComboBox { Height=38,Margin=new Thickness(0,0,0,6) };
            AutomationProperties.SetName(picker,shader?"Shader preview":"Texture preview");
            foreach(var file in installed) picker.Items.Add(file);
            var picture=new Image { Height=168,Stretch=Stretch.Uniform,Visibility=Visibility.Collapsed };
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
                examplePanel.Visibility=Visibility.Collapsed;
                StopDemo();
                examplePanel.Children.Clear();
                picture.Source=null;
                picture.Visibility=enlarge.Visibility=Visibility.Collapsed;
                status.Text="Loading preview…";
                use.Content=current?.Name==name?"Selected":"Use";
                try
                {
                    var sample=await Task.Run(()=>InstalledScene(p,kind,name),token);
                    if(token.IsCancellationRequested) return;
                    if(sample.Image==null) {
                        StartDemo(examplePanel,"shader",sample.Label,160);
                        examplePanel.Visibility=Visibility.Visible;
                        status.Text="In-game recording of this shader • Minecraft 26.3";
                        return;
                    }
                    picture.Source=sample.Image;
                    picture.Visibility=enlarge.Visibility=Visibility.Visible;
                    status.Text=sample.Label;
                }
                catch(Exception) {
                    if(token.IsCancellationRequested) return;
                    Example();
                    status.Text="This ZIP has no local screenshot. Browse downloads for creator images.";
                }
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
        if(tab=="hud") { SaveHud(); return; }
        preset.Enabled=Auto.IsChecked==true;
        preset.AutoKeys=AutoKeys.IsChecked==true;
        IsEnabled=false;
        try
        {
            var result=await Task.Run(()=>{
                Tweaks.Default.Save(preset);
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
            Feedback.Text=result+(tab=="keys" && !preset.AutoKeys?"  Keybinds are paused.":
                tab!="keys" && !preset.Enabled?"  Game settings and packs are paused.":"");
        }
        catch(Exception ex) { Feedback.Text="Check Tweaks. "+ex.Message; }
        finally { IsEnabled=true; }
    }
}
