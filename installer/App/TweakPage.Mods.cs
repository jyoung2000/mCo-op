using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MCoop;

public sealed record ClientAddon(string Group,string Feature,string Name,string Id);

public partial class TweakPage
{
    // Modrinth project IDs fix the publisher. The browser checks releases for this instance.
    private static readonly ClientAddon[] Extras=[
        new("HUD", "Boss bar size", "Bossbar Tweaks", "l7WgyW5u"),
        new("HUD", "Combo display", "Combo Counter", "k2BOKSPn"),
        new("HUD", "Custom F3", "BetterF3", "8shC1gFX"),
        new("HUD", "Mini debug HUD", "MiniHUD", "UMxybHE8"),
        new("HUD", "TPS estimate", "TPS HUD", "2UeET9aA"),
        new("HUD", "Armor bar", "Detail Armor Bar", "hAt6ty93"),
        new("HUD", "Food preview", "AppleSkin", "EsAfCjCV"),
        new("HUD", "Scoreboard", "Scoreboard Overhaul", "2YIQkF2v"),
        new("HUD", "Block & entity info", "Jade 🔍", "nvQzSEkH"),
        new("HUD", "Horse health", "Better Mount HUD", "kqJFAPU9"),
        new("HUD", "Waypoints", "Xaero's Minimap", "1bokaNcj"),
        new("HUD", "World map", "Xaero's World Map", "NcUtCpym"),
        new("HUD", "Team map", "JourneyMap", "lfHFW1mp"),
        new("HUD", "Totem pops", "TotemCounter", "T9R7YTnA"),
        new("HUD", "HUD height", "Raised", "nCQRBEiR"),
        new("Gameplay", "Auto perspective", "Nimble", "Q5UvqqQd"),
        new("Gameplay", "Drop prevention", "Lock & Order", "W9fixfxJ"),
        new("Gameplay", "Elytra swap", "Elytra Swapper", "vITmEkpU"),
        new("Gameplay", "Hitbox colors", "Combat Hitboxes", "geGZinIB"),
        new("Gameplay", "UHC overlay", "Dropped Item Tweaks", "8sg2XRWF"),
        new("Gameplay", "Player animations", "Not Enough Animations", "MPCX6s5C"),
        new("Gameplay", "Viewmodel", "Viewmodel Changer", "ysaoagsq"),
        new("Gameplay", "First person body", "First-person Model", "H5XMjpHi"),
        new("Gameplay", "Perspective", "Freelook", "g4pR0Fmy"),
        new("Gameplay", "Camera motion", "Camera Overhaul", "m0oRwcZx"),
        new("Gameplay", "Damage tilt", "BetterHurtCam", "o4y0N2hu"),
        new("Gameplay", "Chat macros", "Chat Utils", "zGnK8V4w"),
        new("Gameplay", "Inventory locks", "Inventory Profiles Next", "O7RBXm3n"),
        new("Gameplay", "Elytra slot", "Elytra-Slot", "mlbhj1OD"),
        new("Gameplay", "Durability tooltip", "Durability Tooltip", "smUP7V3r"),
        new("Gameplay", "Shulker tooltips", "Shulker Box Tooltip", "2M01OLQq"),
        new("Gameplay", "Mouse tweaks", "Mouse Tweaks", "aC3cM3Vq"),
        new("Gameplay", "Inventory shortcuts", "Tweakeroo", "t5wuYk45"),
        new("Gameplay", "Hotbar animation", "Smooth Swapping", "ydZic5r4"),
        new("Gameplay", "Item pickup", "Item Highlighter", "cVNW5lr6"),
        new("Visuals", "Color saturation", "ColorSaturation (Color Boost)", "fLNnSWgM"),
        new("Visuals", "Clear water", "Clear Water/Lava/PowderSnow", "UFRJve4V"),
        new("Visuals", "Dark mode", "Mindful Darkness", "pzCY6C3e"),
        new("Visuals", "Enchantment glint", "Custom Glint", "FH4YDbIf"),
        new("Visuals", "Fog density", "Simple Fog Control", "Glp1bwYc"),
        new("Visuals", "Block outline", "White Block Outline", "UUje8MEt"),
        new("Visuals", "Brightness", "Gamma Utils (Fullbright)", "wdLuzzEP"),
        new("Visuals", "Fog controls", "Sodium Extra", "PtjYWJkn"),
        new("Visuals", "Time changer", "PolyTime (Time Changer)", "m3kNp1iP"),
        new("Visuals", "Weather changer", "Weather Changer", "nhSHTGyl"),
        new("Visuals", "Item physics", "ItemPhysic Lite", "OuyCgP8t"),
        new("Visuals", "Motion blur", "Motion Blur", "Qbkde6rq"),
        new("Visuals", "Dynamic lights", "LambDynamicLights - Dynamic Lights", "yBW8D80W"),
        new("Visuals", "Loot beams", "Loot Beams: Relooted!", "QWTmZu53"),
        new("Visuals", "Custom FOV", "Custom FOV", "HcQm24Te"),
        new("Visuals", "3D skin layers", "3D Skin Layers", "zV5r3pPn"),
        new("Visuals", "Particles", "Visuality", "rI0hvYcd"),
        new("Visuals", "Connected textures", "Continuity", "1IjD5062"),
        new("Visuals", "Shader loader", "Iris Shaders", "YL57xq9U"),
        new("Visuals", "Zoom controls", "Zoomify (Zoom)", "w7ThoJFB"),
        new("Utility", "Log cleanup", "Log Cleaner", "hwRo6mwQ"),
        new("Utility", "Cross-server chat", "InterChat", "QRVT6oJQ"),
        new("Utility", "Voice chat", "Simple Voice Chat", "9eGKb6K1"),
        new("Utility", "Discord presence", "CraftPresence", "DFqQfIBR"),
        new("Utility", "Custom chat", "Chat Patches", "MOqt4Z5n"),
        new("Utility", "Chat portraits", "Chat Heads", "Wb5oqrBJ"),
        new("Utility", "Chat translation", "Chat Translation", "OvYCO8RT"),
        new("Utility", "World backups", "Simple Backups", "fzSKSXVK"),
        new("Utility", "Keybind search", "Controlling", "xv94TkTM"),
        new("Utility", "Controller", "Controlify (Controller support)", "DOUdJVEm"),
        new("Utility", "Advancements", "Better Advancements", "Q2OqKxDG"),
        new("Utility", "Statistics", "Better Statistics Screen", "n6PXGAoM"),
        new("Utility", "Sound filters", "Sound Physics Remastered", "qyVF9oeo"),
        new("Utility", "Sound levels", "Sound Controller", "uY9zbflw"),
        new("Utility", "Footsteps", "Presence Footsteps", "rcTfTZr3"),
        new("Utility", "Screenshot viewer", "Screenshot Viewer", "laNoi025"),
        new("Utility", "Mod settings", "Mod Menu", "mOgUt4GM"),
        new("Utility", "Entity culling", "Entity Culling", "NNAgCjsB"),
        new("Utility", "Dynamic FPS", "Dynamic FPS", "LQ3K71Q1"),
        new("Utility", "Rendering", "Sodium", "AANobbMI"),
    ];

    private readonly PackCatalog previewCatalog=new();
    private readonly SemaphoreSlim previewSlots=new(4);
    private readonly Dictionary<string,(ImageSource? Source,string Label)> modImages=new();

    private async Task<(ImageSource? Source,string Label)> FetchImage(string id,CancellationToken token)
    {
        await previewSlots.WaitAsync(token);
        try
        {
            if(modImages.TryGetValue(id,out var cached)) return cached;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            var media=await previewCatalog.ProjectMedia(id,timeout.Token);
            var urls=media.Gallery.Take(2).SelectMany(p=>new[]{p.Small,p.Full}).Append(media.Icon);
            foreach(var url in urls.Where(u=>u.Length>0).Distinct())
            {
                try
                {
                    var data=await previewCatalog.Screenshot(url,timeout.Token);
                    var image=await Task.Run(()=>ContentBrowser.DecodeScene(data,440,280),timeout.Token);
                    return modImages[id]=(image,url==media.Icon?"Project icon":"Gallery");
                }
                catch(Exception) when(!timeout.IsCancellationRequested) { /* Try the original image or project icon. */ }
            }
            return modImages[id]=(null,"No preview");
        }
        finally { previewSlots.Release(); }
    }

    private readonly Dictionary<(Profile,string),List<AddonRelease>> modBuilds=new();
    private readonly SemaphoreSlim versionSlots=new(3);
    private bool changingMod;

    private async Task SetModAction(Profile profile,ClientAddon addon,Button button,CancellationToken token)
    {
        try
        {
            await versionSlots.WaitAsync(token);
            (AddonRelease? File,string Action) state;
            try
            {
                if(!modBuilds.TryGetValue((profile,addon.Id),out var versions))
                {
                    var pack=new Pack(PackCatalog.MR,addon.Id,addon.Name,addon.Feature,"",0,default);
                    versions=await previewCatalog.ContentVersions(profile,ContentKind.Mod,pack,token);
                    modBuilds[(profile,addon.Id)]=versions;
                }
                state=await Task.Run(()=>PackCatalog.ModAction(profile,versions),token);
            }
            finally { versionSlots.Release(); }
            if(token.IsCancellationRequested) return;
            button.Content=state.Action;
            button.Tag=state.File;
            button.ToolTip=state.Action switch {
                "Disable"=>"Keep this mod on disk. Other mods may need it.",
                "Enable"=>"Restore this mod for the next launch.",
                "Install"=>"Install "+state.File?.Filename+" and required dependencies into "+profile.Name,
                "Versions"=>"Review preview builds before installing.",
                _=>"No matching build for "+profile.Game+" • "+profile.Loader };
            button.Background=ColorOf(state.Action switch {"Disable"=>"#75433C","Enable"=>"#22666D","Install"=>"#397431",_=>"#35464E"});
            button.IsEnabled=state.Action!="Unavailable";
            AutomationProperties.SetName(button,state.Action+" "+addon.Feature);
        }
        catch(Exception ex) when(!token.IsCancellationRequested)
        {
            button.Content="Retry";
            button.ToolTip=ex.Message;
            button.IsEnabled=true;
        }
        catch(Exception) when(token.IsCancellationRequested) { }
    }

    private async Task QuickMod(ClientAddon addon,Button button,Action refresh)
    {
        if(changingMod) return;
        if(button.Content is "Versions") { browse([Current],ContentKind.Mod,false,addon); refresh(); return; }
        if(button.Tag is not AddonRelease file) { refresh(); return; }
        var profile=Current;
        var action=(string)button.Content;
        changingMod=true;
        IsEnabled=false;
        button.Content="Working…";
        Feedback.Text=addon.Name+"  •  "+profile.Name+"  •  Checking files…";
        try
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var token=timeout.Token;
            if(action=="Install")
            {
                var batch=await previewCatalog.WithDependencies(profile,file,token);
                Feedback.Text=$"Installing {addon.Name} and {batch.Count-1} required files into {profile.Name}…";
                await Task.Run(()=>previewCatalog.InstallContent(profile,scanRoots,batch,null,token),token);
            }
            else await Task.Run(()=>PackCatalog.ToggleMod(profile,scanRoots,file,action=="Enable",token),token);
            Feedback.Text=addon.Name+"  •  "+profile.Name+"  •  "+(action=="Disable"?"Disabled. Dependencies kept.":"Enabled for the next launch.");
        }
        catch(Exception ex) { Feedback.Text=addon.Name+"  •  "+ex.Message; }
        finally
        {
            changingMod=false;
            IsEnabled=true;
            refresh();
        }
    }

    private void ModLibrary()
    {
        Heading.Text="Client mods  •  "+Extras.Length+" optional projects";
        Hint.Text="Install adds a compatible release and required files. Select the image to review versions.";
        Art.Source=PixelArt.Panorama("Client mods");
        Emblem.Source=PixelArt.Glyph("mods");
        Feedback.Text="Only install mods you trust. They run when you start Minecraft. Disabling a shared mod can affect other mods.";
        ScopeNote.Text="Installs apply only to the selected instance.";
        var supported=Current.Loader is "Fabric" or "NeoForge" or "Forge" or "Cleanroom";
        if(!supported) Feedback.Text="Choose a modded instance under Apply to.";
        Fields.Margin=new Thickness(0,0,5,0);
        var bar=new DockPanel { Margin=new Thickness(0,0,0,6) };
        var query=new TextBox {Height=34,MinWidth=130,VerticalContentAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(query,"Find client mods");
        var groups=new WrapPanel();
        bar.Children.Add(groups);
        bar.Children.Add(new TextBlock {Text="Search",Foreground=Brushes.Wheat,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,9,0)});
        bar.Children.Add(query);
        var container=new StackPanel();
        DockPanel.SetDock(bar,Dock.Top);
        var body=new DockPanel();
        body.SetBinding(HeightProperty,new System.Windows.Data.Binding("ViewportHeight"){Source=Scroll});
        body.Children.Add(bar);
        var list=new ScrollViewer {Content=container,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        body.Children.Add(list);
        Fields.Children.Add(body);
        var pending=new List<(ClientAddon Mod,Image Picture,TextBlock Caption,Button Action)>();
        async Task ShowPreview(ClientAddon mod,Image picture,TextBlock caption,CancellationToken token)
        {
            try
            {
                var (image,label)=await FetchImage(mod.Id,token);
                if(token.IsCancellationRequested) return;
                picture.Source=image;
                caption.Text=label;
                picture.Stretch=label=="Gallery"?Stretch.UniformToFill:Stretch.Uniform;
                if(image!=null) picture.ToolTip=new Image { Source=image,MaxWidth=440,MaxHeight=280 };
            }
            catch(Exception) { if(!token.IsCancellationRequested) caption.Text="Preview unavailable"; }
        }
        void LoadVisible()
        {
            if(previewRequest==null || previewRequest.IsCancellationRequested || !list.IsLoaded || tab!="mods") return;
            foreach(var row in pending.ToArray())
            {
                if(!row.Picture.IsLoaded) continue;
                var y=row.Picture.TranslatePoint(new Point(),list).Y;
                if(y < -100 || y > list.ActualHeight+40) continue;
                pending.Remove(row);
                _=ShowPreview(row.Mod,row.Picture,row.Caption,previewRequest.Token);
                if(supported) _=SetModAction(Current,row.Mod,row.Action,previewRequest.Token);
            }
        }
        list.ScrollChanged+=(_,_)=>LoadVisible();
        string selected="All";
        void Refresh()
        {
            foreach(Button b in groups.Children)
                b.Background=ColorOf((string)b.Content==selected?"#37744B":"#35464E");
            previewRequest?.Cancel();
            previewRequest=new();
            pending.Clear();
            container.Children.Clear();
            double offset=list.VerticalOffset;
            var filter=query.Text.Trim();
            var items=Extras.Where(a=>(selected=="All" || selected==a.Group) &&
                (a.Feature+" "+a.Name).Contains(filter,StringComparison.OrdinalIgnoreCase));
            foreach(var group in items.GroupBy(a=>a.Group))
            {
                var header=Text(group.Key.ToUpperInvariant());
                header.Foreground=Brushes.LightSkyBlue;
                container.Children.Add(header);
                var cards=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
                container.Children.Add(cards);
                foreach(var addon in group)
                {
                    var panel=new DockPanel();
                    var picture=new Image {Width=116,Height=72};
                    RenderOptions.SetBitmapScalingMode(picture,BitmapScalingMode.HighQuality);
                    panel.Children.Add(new Border {Child=picture,ClipToBounds=true,Background=ColorOf("#111C24"),Margin=new Thickness(0,0,12,0)});
                    var caption=new TextBlock {Text="Loading preview…",Foreground=Brushes.LightSkyBlue,FontSize=12,Margin=new Thickness(0,6,0,0)};
                    var action=new Button {Content="Checking…",MinHeight=38,Width=98,Padding=new Thickness(2),
                        Background=ColorOf("#35464E"),FontSize=13,IsEnabled=false,Margin=new Thickness(0,0,6,6)};
                    ToolTipService.SetShowOnDisabled(action,true);
                    pending.Add((addon,picture,caption,action));
                    var labels=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                    labels.Children.Add(new TextBlock { Text=addon.Feature,Foreground=Brushes.LightGreen,FontWeight=FontWeights.Bold,
                        TextWrapping=TextWrapping.Wrap,FontSize=13 });
                    labels.Children.Add(new TextBlock { Text=addon.Name,Foreground=Brushes.White,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis });
                    labels.Children.Add(caption);
                    panel.Children.Add(labels);
                    var card=new Button {Content=panel,Margin=new Thickness(0,0,6,6),Background=ColorOf("#293D48"),
                        HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,6,10,6),
                        IsEnabled=supported};
                    AutomationProperties.SetName(card,addon.Feature);
                    card.Click+=(_,_)=>{ browse([Current],ContentKind.Mod,false,addon); Refresh(); };
                    action.Click+=async (_,_)=>await QuickMod(addon,action,Refresh);
                    var pair=new DockPanel();
                    DockPanel.SetDock(action,Dock.Right);
                    pair.Children.Add(action);
                    pair.Children.Add(card);
                    cards.Children.Add(pair);
                }
            }
            list.ScrollToVerticalOffset(offset);
            list.Dispatcher.InvokeAsync(LoadVisible,System.Windows.Threading.DispatcherPriority.Loaded);
            if(container.Children.Count==0) container.Children.Add(Text("No matches. Try a different name or group."));
        }
        foreach(string name in Extras.Select(a=>a.Group).Distinct().Prepend("All"))
        {
            var b=new Button {Content=name,Margin=new Thickness(0,0,5,0),Padding=new Thickness(8,1,8,1),MinHeight=34};
            b.Click+=(_,_)=>{selected=name;list.ScrollToHome();Refresh();};
            groups.Children.Add(b);
        }
        query.TextChanged+=(_,_)=>{ list.ScrollToHome();Refresh(); };
        Refresh();
    }
}
