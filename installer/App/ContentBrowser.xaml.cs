using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MCoop;

public partial class ContentBrowser : UserControl
{
    private readonly Profile profile;
    private readonly string[] roots;
    private readonly PackCatalog catalog=new();
    private readonly SemaphoreSlim art=new(4);
    private readonly Brush selected=new SolidColorBrush(Color.FromRgb(63,116,49));
    private readonly Brush active=new SolidColorBrush(Color.FromRgb(70,102,145));
    private ContentKind kind;
    private string source=PackCatalog.AllSources;
    private bool NativeSource=>source is PackCatalog.MR or PackCatalog.AllSources;
    private CatalogFilters filters=null!;
    private bool customized;
    private readonly Dictionary<(string,string),List<AddonRelease>> verified=new();
    private Profile[] Eligible=>PackTargets.Length>0 ? [profile] :
        OtherInstances.Prepend(profile).DistinctBy(p=>(p.Game,p.Loader)).ToArray();
    private Profile[] ModTargets=>loaderId!=null?[profile]:Eligible.Where(filters.Accepts)
        .Where(p=>kind switch {
            ContentKind.DataPack=>PackCatalog.SupportsDataPacks(p),
            ContentKind.Mod=>p.Loader is "Fabric" or "NeoForge" or "Forge" or "Cleanroom",
            ContentKind.Shader=>p.Game!="1.12.2" && p.Loader is "Fabric" or "NeoForge" or "Forge",
            _=>true
        }).ToArray();
    private bool Primary(Profile p)=>p.Game==profile.Game && p.Loader==profile.Loader;
    private bool PrimaryFile(AddonRelease f)=>f.Loader==profile.Loader && f.Game==profile.Game;
    private bool OtherTarget=>ModTargets.Any(t=>!Primary(t));
    private string ReleaseName(AddonRelease f)=>OtherTarget?$"{f.Game}  •  {f.Loader}  •  {f.Display}":f.Display;
    private CancellationTokenSource search=new(),details=new();
    private CancellationTokenSource? operation;
    private List<AddonRelease> releases=[];
    private AddonRelease? choice;
    private Window OwnerWindow=>Window.GetWindow(this);
    public bool Changed { get; private set; }

    internal Profile[] PackTargets { get; init; }=[];
    internal Dictionary<Profile,string> InstalledPacks { get; }=new();
    internal Profile[] OtherInstances { get; init; }=[];
    private readonly HashSet<Profile> extras=new();
    private Profile[] ActiveTargets=>PackTargets.Length>0?PackTargets:
        kind is not (ContentKind.Mod or ContentKind.DataPack) && NativeSource && !OtherTarget ? [profile,..extras] : [profile];
    private bool Multiple=>ActiveTargets.Length>1;

    private void TargetHeading()
    {
        Heading.Text=Multiple?$"{ActiveTargets.Length} Minecraft versions":profile.Name;
        Location.Text=Multiple?"Minecraft "+string.Join("  •  ",ActiveTargets.Select(t=>t.Game))+"   /   Review each release before installing"
            :$"Minecraft {profile.Game}  •  {profile.Loader}  /  {PackCatalog.DirectoryName(kind)}";
        if(kind==ContentKind.DataPack) Location.Text=$"Minecraft {profile.Game}  •  Choose a world before installing";
        Local.IsEnabled=Installed.IsEnabled=!Multiple && (kind!=ContentKind.DataPack || PackCatalog.SupportsDataPacks(profile));
        if(PackTargets.Length>0) Cf.IsEnabled=Pm.IsEnabled=!Multiple;
    }

    private void ExtraVersions()
    {
        MoreVersions.Children.Clear();
        MoreVersions.Visibility=Visibility.Collapsed;
        if(kind is ContentKind.Mod or ContentKind.DataPack || !NativeSource || OtherInstances.Length==0 || OtherTarget) { extras.Clear(); return; }
        var others=OtherInstances.Where(p=>p.Game!=profile.Game && (kind!=ContentKind.Shader ||
            p.Game!="1.12.2" && p.Loader is "Fabric" or "NeoForge" or "Forge")).DistinctBy(p=>p.Game).ToArray();
        extras.IntersectWith(others);
        if(others.Length==0) return;
        MoreVersions.Visibility=Visibility.Visible;
        MoreVersions.Children.Add(new TextBlock { Text="Also install for",Foreground=Brushes.Wheat,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0) });
        foreach(var target in others)
        {
            var check=MainWindow.VersionCheck(target.Game,"Also install for Minecraft "+target.Game,extras.Contains(target));
            check.ToolTip=target.Name+" • "+target.Loader;
            check.Checked+=(_,_)=>{extras.Add(target);TargetHeading();};
            check.Unchecked+=(_,_)=>{extras.Remove(target);TargetHeading();};
            MoreVersions.Children.Add(check);
        }
    }
    private string? loaderId;
    private readonly string? pinnedDescription;
    public ContentBrowser(Profile p,string[] scanRoots,ContentKind? initial = null,bool loaderOnly = false,ClientAddon? project=null)
    {
        InitializeComponent();
        profile=p;
        roots=scanRoots;
        Heading.Text=p.Name;
        bool modded=p.Loader is "Fabric" or "Forge" or "NeoForge" or "Cleanroom";
        Mods.IsEnabled=Shaders.IsEnabled=modded;
        DataPacks.IsEnabled=PackCatalog.SupportsDataPacks(p);
        DataPacks.ToolTip=DataPacks.IsEnabled?"Add data packs to a saved Java world":"Datapacks require Minecraft Java 1.13 or newer.";
        ToolTipService.SetShowOnDisabled(DataPacks,true);
        kind=modded?ContentKind.Mod:ContentKind.ResourcePack;
        if (initial != null) kind=initial.Value;
        if (loaderOnly)
        {
            source=PackCatalog.MR;
            loaderId=p.Loader=="Forge" ? "GchcoXML" : "YL57xq9U";
            Query.Text=p.Loader=="Forge" ? "Oculus" : "Iris";
        }
        if(project!=null)
        {
            source=PackCatalog.MR;
            loaderId=project.Id;
            Query.Text=project.Name;
            pinnedDescription=project.Feature+"  •  Optional mod for "+p.Loader;
        }
        if (!modded) Mods.ToolTip=Shaders.ToolTip="Choose a supported modded profile for mods and shaders.";
        Loaded+=async (_,_)=>{
            filters=new CatalogFilters(Eligible.Select(p=>p.Game),Eligible.Select(p=>p.Loader),
                PackTargets.Length>1?[PackCatalog.MR]:[PackCatalog.MR,PackCatalog.Curse,PackCatalog.Planet]);
            filters.Set("Minecraft",profile.Game);
            filters.Search+=async ()=>await Fetch();
            filters.Changed+=()=>{
                customized=true;
                source=PackCatalog.AllSources;
                loaderId=null;
                Schedule();
            };
            FilterHost.Content=filters;
            Query.TextChanged+=(_,_)=>{ loaderId=null; Schedule(); };
            OwnerWindow.Closing+=(_,e)=>
            {
                if (operation!=null) { e.Cancel=true; operation.Cancel(); return; }
                filters.Stop();
                search.Cancel();
                details.Cancel();
                CloseWeb();
            };
            if(PackTargets.Length>0 && !loaderOnly)
            {
                Kinds.IsEnabled=false;
                if(Multiple) Local.IsEnabled=Cf.IsEnabled=Pm.IsEnabled=Installed.IsEnabled=false;
            }
            Query.Focus();
            await Fetch();
        };
    }

    private void State(string message,bool busy=false)
    {
        Status.Text=message;
        Status.ToolTip=message;
        Progress.Visibility=busy ? Visibility.Visible : Visibility.Hidden;
    }

    private void Highlight()
    {
        ExtraVersions();
        TargetHeading();
        ReleaseLabel.Text=kind switch
        {
            ContentKind.DataPack=>"Datapack version",
            ContentKind.Shader=>"Shader version",
            ContentKind.ResourcePack=>"Texture pack version",
            _=>"Mod version"
        };
        GameLabel.Text="Minecraft "+string.Join(" / ",ModTargets.Select(t=>t.Game).Distinct());
        Location.ToolTip=Path.Combine(profile.Folder,PackCatalog.DirectoryName(kind));
        if(kind==ContentKind.DataPack) Location.ToolTip=Path.Combine(profile.Folder,"saves","<world>","datapacks");
        DataPacks.Background=kind==ContentKind.DataPack?selected:Brushes.DimGray;
        Mods.Background=kind==ContentKind.Mod?selected:Brushes.DimGray;
        Shaders.Background=kind==ContentKind.Shader?selected:Brushes.DimGray;
        Packs.Background=kind==ContentKind.ResourcePack?selected:Brushes.DimGray;
        Every.Background=source==PackCatalog.AllSources && filters.Sources.Length==3?selected:Brushes.DimGray;
        if(OtherTarget && source!=PackCatalog.Planet)
        {
            Heading.Text=ModTargets.Length==1?ModTargets[0].Name:"Matching instances";
            Location.Text="Minecraft  "+string.Join("  /  ",ModTargets.Select(t=>t.Game+" "+t.Loader));
        }
        Mr.Background=source==PackCatalog.MR?active:Brushes.DimGray;
        Cf.Background=source==PackCatalog.Curse?active:Brushes.DimGray;
        Pm.Background=source==PackCatalog.Planet?active:Brushes.DimGray;
        if(source==PackCatalog.AllSources && filters.Sources.Length<3)
        {
            if(filters.Sources.Contains(PackCatalog.MR)) Mr.Background=selected;
            if(filters.Sources.Contains(PackCatalog.Curse)) Cf.Background=selected;
            if(filters.Sources.Contains(PackCatalog.Planet)) Pm.Background=selected;
        }
        Installed.Background=Files.IsVisible?active:Brushes.DimGray;
        Hint.Text=kind switch
        {
            ContentKind.DataPack=>"Datapacks run commands and can change your world. Back up your save first. Choose a closed world to install.",
            ContentKind.Mod=>"Only install mods you trust. Mods run code when Minecraft starts. Required downloads are listed before installation.",
            ContentKind.Shader=>"Use a compatible shader loader. Select the installed shader in Minecraft’s video settings.",
            _=>"Enable the installed pack in Minecraft under Options → Resource Packs."
        };
        FindLoader.Visibility=PackTargets.Length==0 && kind==ContentKind.Shader && profile.Game!="1.12.2" ? Visibility.Visible : Visibility.Collapsed;
        FindLoader.Content=profile.Loader=="Forge"?"Find Oculus":"Find Iris";
        Install.Content=kind switch { ContentKind.Mod=>"Install mod",ContentKind.DataPack=>"Add to world…",ContentKind.Shader=>"Install shader",_=>"Install resource pack" };
    }

    private async void LoaderClick(object sender,RoutedEventArgs e)
    {
        kind=ContentKind.Mod;
        source=PackCatalog.MR;
        filters.Set("Sources",source);
        Query.Text=profile.Loader=="Forge"?"Oculus":"Iris";
        await Fetch();
    }
    private async void KindClick(object sender,RoutedEventArgs e)
    {
        loaderId=null;
        kind=sender==Mods?ContentKind.Mod:sender==Shaders?ContentKind.Shader:sender==DataPacks?ContentKind.DataPack:ContentKind.ResourcePack;
        fileWorld=null;
        if (Files.IsVisible) ShowFiles();
        else await Fetch();
    }
    private async void SourceClick(object sender,RoutedEventArgs e)
    {
        loaderId=null;
        source=sender==Every?PackCatalog.AllSources:sender==Mr?PackCatalog.MR:sender==Cf?PackCatalog.Curse:PackCatalog.Planet;
        filters.Set("Sources",source==PackCatalog.AllSources?null:source);
        if(TryShowSite()) { filters.Stop(); details.Cancel(); Highlight(); return; }
        await Fetch();
    }
    private async void QueryKey(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Enter) { e.Handled=true; await Fetch(); }
    }
    private async void SearchClick(object sender,RoutedEventArgs e)=>await Fetch();

    private void Schedule()
    {
        if(operation!=null || !IsLoaded) return;
        Reset();
        Highlight();
        State("Updating results…",true);
        filters.Schedule();
    }

    private void Reset()
    {
        filters.Stop();
        verified.Clear();
        Counts.Text="";
        search.Cancel();
        details.Cancel();
        CloseWeb();
        search=new();
        choice=null;
        releases=[];
        Counts.Text="";
        Listing.ItemsSource=null;
        Chosen.Text="Choose a result";
        Description.Text=FileNameText.Text=Empty.Text="";
        Preview.Source=null;
        Gallery.Visibility=Visibility.Collapsed;
        Scene.Source=null;
        Versions.Content="Select an item";
        Versions.IsEnabled=Install.IsEnabled=false;
        Native.Visibility=Files.Visibility=Site.Visibility=Visibility.Collapsed;
        Downloaded.Visibility=Visibility.Collapsed;
    }

    private async Task Fetch()
    {
        if (operation!=null) return;
        Reset();
        Highlight();
        var ct=search.Token;
        if(PackCatalog.LooksLikeLink(Query.Text))
        {
            State("Search by project name here. Open modpack links from the library.");
            return;
        }
        var targets=ModTargets;
        var selectedSources=source==PackCatalog.AllSources?filters.Sources:new[]{source};
        if(targets.Length==0 || selectedSources.Length==0)
        {
            State("Choose a source and a Minecraft version and loader with an eligible instance.");
            return;
        }
        var web=selectedSources.Where(s=>s==PackCatalog.Planet || s==PackCatalog.Curse && kind!=ContentKind.Mod).ToArray();
        bool native=selectedSources.Any(s=>!web.Contains(s));
        if(!Multiple && (!native || !string.IsNullOrWhiteSpace(Query.Text)))
            foreach(var site in web)
                if(native || site!=web[0]) _=Browse(ct,site);
        if(!native)
        {
            await Browse(ct,activeSite:web[0]);
            return;
        }
        Native.Visibility=Visibility.Visible;
        State("Searching selected sources…",true);
        try
        {
            var results=new SearchResults(Listing,Counts,catalog,art,ct);
            async Task<bool> Match(Pack pack,CancellationToken token)
            {
                var files=new List<AddonRelease>();
                foreach(var target in targets)
                {
                    token.ThrowIfCancellationRequested();
                    try { files.AddRange(await catalog.ContentVersions(target,kind,pack,token)); }
                    catch(Exception ex) when(ex is IOException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException)
                    { /* A missing build for one target need not exclude the others. */ }
                }
                token.ThrowIfCancellationRequested();
                if(files.Count==0) return false;
                verified[(pack.Source,pack.Id)]=files;
                return true;
            }
            if(loaderId!=null)
                results.Show(new([new(PackCatalog.MR,loaderId,Query.Text,pinnedDescription??"Shader loader for "+profile.Loader,"",0,default)],[],[]));
            else
                await catalog.SearchAcross(Query.Text,results.Show,ct,targets[0],kind,targets,selectedSources,
                    customized && filters.Narrowed ? Match:null);
            if(!ct.IsCancellationRequested && !Multiple && web.Length>0)
                Counts.Text+="   •   Web tabs    "+string.Join(" / ",web)+" (site filters)";
            if(!ct.IsCancellationRequested && Listing.Items.Count==0 && Native.IsVisible)
            {
                Empty.Text="No catalog matches. Try a web tab or change the search.";
                State("No matching catalog results.");
            }
        }
        catch (Exception ex) { if (!ct.IsCancellationRequested) State($"Search failed. {ex.Message}"); }
    }

    private async void Pick(object sender,SelectionChangedEventArgs e)
    {
        if (Listing.SelectedItem is not CatalogResult row || operation!=null || Native.Visibility!=Visibility.Visible) return;
        details.Cancel();
        details=new();
        var ct=details.Token;
        DetailsPanel.ScrollToTop();
        if(kind!=ContentKind.Mod || (pinnedDescription!=null && loaderId==row.Item.Id)) _=LoadGallery(row.Item,ct);
        Chosen.Text=row.Item.Name;
        Description.Text=row.Item.Summary;
        Description.ToolTip=Description.Text;
        Preview.SetBinding(Image.SourceProperty,new System.Windows.Data.Binding(nameof(row.Art)) { Source=row });
        Versions.IsEnabled=Install.IsEnabled=false;
        choice=null;
        FileNameText.Text="";
        Versions.Content="Checking versions…";
        State("Checking Minecraft and loader versions…",true);
        try
        {
            var targets=ModTargets;
            var groups=verified.TryGetValue((row.Item.Source,row.Item.Id),out var cached)
                ? new List<AddonRelease>?[]{cached}
                : await Task.WhenAll(targets.Select(async target=>{
                try { return await catalog.ContentVersions(target,kind,row.Item,ct); }
                catch(Exception ex) when(targets.Length>1 && ex is IOException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException)
                { return null; }
            }));
            var matches=groups.Where(g=>g!=null).SelectMany(g=>g!).ToList();
            if (ct.IsCancellationRequested) return;
            releases=matches;
            if (matches.Count==0)
            {
                Versions.Content="No matching release";
                State(groups.Any(g=>g==null)?"Could not check every loader. Try again or choose another source.":
                    $"No matching file for Minecraft {profile.Game} on {string.Join(", ",targets.Select(t=>t.Loader))}.");
                return;
            }
            GameLabel.Text="Minecraft "+string.Join(" / ",matches.Select(f=>f.Game).Distinct());
            if(!PrimaryFile(matches[0]))
            {
                Versions.IsEnabled=true;
                Versions.Content="Choose an instance  ▼";
                State("Choose a matching version and loader to switch instances.");
                return;
            }
            Choose(matches[0]);
            State(groups.Any(g=>g==null)?"Some loaders could not be checked. Showing verified matches.":
                $"{matches.Count} matching file(s)  •  Select the version to change it.");
        }
        catch (Exception ex) { if (!ct.IsCancellationRequested) { Versions.Content="Unavailable"; State(ex.Message); } }
    }

    private void Choose(AddonRelease file)
    {
        choice=file;
        var label=ReleaseName(file);
        GameLabel.Text="Minecraft "+file.Game;
        Versions.Content=(label.Length>32?label[..30]+"…":label)+"  ▼";
        Versions.ToolTip=$"{ReleaseLabel.Text}  {file.Display}\nMinecraft {file.Game}";
        FileNameText.Text=file.Filename;
        if(!PrimaryFile(file))
        {
            var dest=ModTargets.First(t=>t.Loader==file.Loader && t.Game==file.Game);
            FileNameText.Text=$"Install into {dest.Name}  •  {dest.Loader}\n{file.Filename}";
            State("Alternate instance selected. Confirm the destination before installation.");
        }
        else if(ModTargets.Length>1) State("Install into "+profile.Name+"  •  "+profile.Loader);
        Versions.IsEnabled=Install.IsEnabled=true;
    }
    private void VersionsClick(object sender,RoutedEventArgs e)
    {
        var menu=new ContextMenu { PlacementTarget=Versions,MaxHeight=320, Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth=Versions.ActualWidth,Background=new SolidColorBrush(Color.FromRgb(22,35,45)),BorderBrush=Brushes.SlateGray };
        // Put the first compatible build for every loader within reach.
        foreach (var f in releases.GroupBy(r=>(r.Game,r.Loader)).SelectMany(group=>group.Select((value,index)=>(value,index)))
            .OrderBy(entry=>entry.index).Select(entry=>entry.value))
        {
            var label=ReleaseName(f);
            var item=new MenuItem { Header=(f==choice?"✓  ":"   ")+label, Foreground=f==choice?Brushes.LightGreen:Brushes.White,Style=(Style)FindResource("ProfileAction"),ToolTip=$"{ReleaseLabel.Text}  {f.Label}\nMinecraft {f.Game}\n{f.Filename}" };
            System.Windows.Automation.AutomationProperties.SetName(item,label);
            item.Click+=(_,_)=>Choose(f);
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }

    private string? fileWorld;
    private string? ChooseWorld(Profile destination)
    {
        var worlds=PackCatalog.Worlds(destination);
        if(worlds.Length==0) throw new IOException($"Create a world in {destination.Name} first, then close Minecraft.");
        var panel=new DockPanel {Margin=new Thickness(18)};
        var dialog=new Window {Title="Choose a world",Content=panel,Owner=OwnerWindow,Icon=OwnerWindow.Icon,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,
            Width=510,Height=Math.Min(520,190+worlds.Length*68),MinWidth=350,MinHeight=250};
        var header=new TextBlock {Text="Choose a world",Style=(Style)FindResource("Title")};
        DockPanel.SetDock(header,Dock.Top);
        panel.Children.Add(header);
        var detail=new TextBlock {Text=$"{destination.Name}  •  Minecraft {destination.Game}  •  {destination.Loader}",
            Foreground=Brushes.Wheat,Margin=new Thickness(0,4,0,14),TextWrapping=TextWrapping.Wrap};
        DockPanel.SetDock(detail,Dock.Top);
        panel.Children.Add(detail);
        var cancel=new Button {Content="Cancel",IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(cancel,Dock.Bottom);
        panel.Children.Add(cancel);
        var list=new StackPanel();
        panel.Children.Add(new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        string? picked=null;
        foreach(var name in worlds)
        {
            var row=new DockPanel();
            row.Children.Add(PixelArt.MenuIcon("texture",32));
            row.Children.Add(new TextBlock {Text=name,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis});
            var button=new Button {Content=row,ToolTip=name,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Background=new SolidColorBrush(Color.FromRgb(47,69,78)),Margin=new Thickness(0,0,4,6),Padding=new Thickness(12,9,12,9)};
            System.Windows.Automation.AutomationProperties.SetName(button,"Choose world "+name);
            button.Click+=(_,_)=>{picked=name; dialog.DialogResult=true;};
            list.Children.Add(button);
        }
        return dialog.ShowDialog()==true?picked:null;
    }

    private void InstalledClick(object sender,RoutedEventArgs e)=>ShowFiles();
    private void ShowFiles()
    {
        Reset();
        Files.Visibility=Visibility.Visible;
        Highlight();
        try
        {
            fileWorld=null;
            if(kind==ContentKind.DataPack && (fileWorld=ChooseWorld(profile))==null)
            {
                FileList.ItemsSource=null;
                State("Choose Installed to select a world.");
                return;
            }
            var files=PackCatalog.InstalledContent(profile,kind,fileWorld);
            if(fileWorld!=null) Location.Text=profile.Name+"  /  "+fileWorld+"  /  datapacks";
            FileList.ItemsSource=files;
            State($"{files.Length} installed  •  Choose a provider to find more.");
        }
        catch (Exception ex) { FileList.ItemsSource=null; State(ex.Message); }
    }
    private void FolderClick(object sender,RoutedEventArgs e)
    {
        try
        {
            if(kind==ContentKind.DataPack && fileWorld==null && (fileWorld=ChooseWorld(profile))==null) return;
            var dir=PackCatalog.ContentDirectory(profile,kind,fileWorld);
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
        }
        catch(Exception ex) { State(ex.Message); }
    }

    private async void LocalClick(object sender,RoutedEventArgs e)
    {
        var picker=new OpenFileDialog { Title="Select a file for "+profile.Name,
            Filter=kind==ContentKind.Mod?"Java mod (*.jar)|*.jar":"Java pack (*.zip)|*.zip",
            CheckFileExists=true,Multiselect=false };
        if (picker.ShowDialog(OwnerWindow)==true) await Add(null,picker.FileName);
    }
    private async void InstallClick(object sender,RoutedEventArgs e)
    {
        if (choice is {} release) await Add(release,null);
    }

    private async Task Add(AddonRelease? selectedFile,string? local)
    {
        if (operation!=null) return;
        filters.Stop();
        using var cts=new CancellationTokenSource();
        operation=cts;
        MoreVersions.IsEnabled=Sources.IsEnabled=Kinds.IsEnabled=Native.IsEnabled=Local.IsEnabled=Installed.IsEnabled=Site.IsEnabled=Downloaded.IsEnabled=false;
        Done.Content="Cancel";
        try
        {
            var destination=selectedFile!=null ?
                ModTargets.First(t=>t.Loader==selectedFile.Loader && t.Game==selectedFile.Game) : profile;
            string? world=null;
            if(kind==ContentKind.DataPack && (world=ChooseWorld(destination))==null)
            {
                State("No world selected. No files changed.");
                return;
            }
            State("Checking the selection and required files…",true);
            List<AddonRelease> batch=selectedFile==null?[]:await catalog.WithDependencies(destination,selectedFile,cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            string list=local??string.Join("\n",batch.Select(f=>f.Filename));
            var warning=local!=null?"Check the source, game version, loader and dependencies yourself. Local files have no provider checksum.":
                "Required dependencies are included. Existing files are preserved.";
            if (selectedFile!=null)
                list=$"{ReleaseLabel.Text}  {selectedFile.Label}\nMinecraft {selectedFile.Game}  •  {destination.Loader}\n\n"+list;
            var extra=new List<(Profile Profile,AddonRelease File)>();
            if(Multiple)
            {
                if(selectedFile==null || kind==ContentKind.Mod) throw new IOException("Choose one instance for local files and mods.");
                list=profile.Name+"\n"+list;
                foreach(var target in ActiveTargets.Skip(1))
                {
                    var file=await catalog.MatchingPack(target,selectedFile,cts.Token);
                    extra.Add((target,file));
                    list+=$"\n\n{target.Name}\n{ReleaseLabel.Text}  {file.Label}\nMinecraft {target.Game}  •  {target.Loader}\n{file.Filename}";
                }
                warning="Each instance gets its own compatible release. Review all versions before installing.";
                cts.Token.ThrowIfCancellationRequested();
            }
            if(world!=null)
            {
                list=$"World  •  {world}\n{destination.Name}  /  Minecraft {destination.Game}  /  saves/{world}/datapacks\n\n"+list;
                warning="Datapacks may run commands or permanently change world generation. Back up this world first. "+warning;
            }
            if (!Confirm(list,warning,destination)) { State("Installation canceled."); return; }
            var progress=new Progress<string>(s=>{if(operation==cts) State(s,true);});
            var result=await Task.Run(()=>local==null?
                catalog.InstallContent(destination,roots,batch,progress,cts.Token,world):
                catalog.ImportContent(profile,roots,kind,local,cts.Token,world));
            Changed|=result.Length!=0;
            if(kind is ContentKind.Shader or ContentKind.ResourcePack)
            {
                InstalledPacks.Clear();
                InstalledPacks[destination]=selectedFile?.Filename ?? Path.GetFileName(local)!;
            }
            if (selectedFile!=null && kind is ContentKind.Shader or ContentKind.ResourcePack && Scene.Source is System.Windows.Media.Imaging.BitmapSource image)
                await KeepPreview(destination,kind,selectedFile.Filename,image);
            foreach(var (target,file) in extra)
            {
                await Task.Run(()=>catalog.InstallContent(target,roots,[file],progress,cts.Token));
                InstalledPacks[target]=file.Filename;
                Changed=true;
                if(Scene.Source is System.Windows.Media.Imaging.BitmapSource preview)
                    await KeepPreview(target,kind,file.Filename,preview);
            }
            string next=kind switch { ContentKind.Mod=>"Start Minecraft to load the mod.",
                ContentKind.DataPack=>$"Open {world} to load it.",
                ContentKind.Shader=>"Enable it in your shader loader’s video settings.",_=>"Enable it in Options → Resource Packs." };
            State(Multiple?$"Installed compatible releases for {InstalledPacks.Count} Minecraft versions.":result.Length==0?"Already installed. No files changed.":$"Installed {result.Length} file(s) in {destination.Name}. {next}");
            Downloaded.Visibility=Visibility.Collapsed;
            if (Files.IsVisible)
            {
                fileWorld=world;
                FileList.ItemsSource=PackCatalog.InstalledContent(destination,kind,world);
            }
        }
        catch(OperationCanceledException) when (cts.IsCancellationRequested) { State("Installation canceled. Completed installs are kept."); }
        catch(Exception ex) { State($"Installation stopped. {ex.Message}"); }
        finally
        {
            operation=null;
            MoreVersions.IsEnabled=Sources.IsEnabled=Kinds.IsEnabled=Native.IsEnabled=Local.IsEnabled=Installed.IsEnabled=Site.IsEnabled=Downloaded.IsEnabled=true;
            if(PackTargets.Length>0 && loaderId==null) Kinds.IsEnabled=false;
            TargetHeading();
            Done.Content="Done";
        }
    }

    private bool Confirm(string list,string warning,Profile destination)
    {
        var panel=new DockPanel {Margin=new Thickness(20)};
        var window=new Window { Title="Review installation",Owner=OwnerWindow,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=Math.Min(585,OwnerWindow.ActualWidth),Height=Math.Min(435,OwnerWindow.ActualHeight),
            Background=Background,Foreground=Foreground,Content=panel,Icon=OwnerWindow.Icon,MinWidth=430,MinHeight=290 };
        var title=new TextBlock { Text=Multiple?$"Install in {ActiveTargets.Length} instances?":"Install in "+destination.Name+"?",Style=(Style)FindResource("Title"),TextTrimming=TextTrimming.CharacterEllipsis };
        DockPanel.SetDock(title,Dock.Top);
        panel.Children.Add(title);
        var actions=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var accept=new Button { Content="Install files",Background=selected,Margin=new Thickness(8,0,0,0) };
        accept.Click+=(_,_)=>window.DialogResult=true;
        actions.Children.Add(new Button {Content="Cancel",IsCancel=true});
        actions.Children.Add(accept);
        DockPanel.SetDock(actions,Dock.Bottom);
        panel.Children.Add(actions);
        var caution=new TextBlock {Text=warning+" Only install content you trust.",Foreground=Brushes.Wheat,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,12)};
        DockPanel.SetDock(caution,Dock.Bottom);
        panel.Children.Add(caution);
        panel.Children.Add(new ScrollViewer {Content=new TextBlock {Text=list,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(12)},
            Background=new SolidColorBrush(Color.FromRgb(22,21,27)),Margin=new Thickness(0,14,0,0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        return window.ShowDialog()==true;
    }
    private void CloseClick(object sender,RoutedEventArgs e)
    {
        if (operation!=null) { operation.Cancel(); State("Canceling…",true); }
        else OwnerWindow.Close();
    }
}

public partial class MainWindow
{
    private async void ContentClick(object sender,RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Row row } || !row.CanAddContent || scanning!=null || installing || launching) return;
        var browser=new ContentBrowser(row.Plan.Profile,Roots) {
            OtherInstances=IdleProfiles.Where(plan=>!plan.SharedFolder && plan.Profile.SetupIssue==null &&
                plan.State!=State.Blocked && !Installer.InUse(plan.Profile)).Select(plan=>plan.Profile)
                .OrderByDescending(IntegratedPrism.Default.Owns).ThenBy(p=>p.Name).ToArray()
        };
        var window=Dialog("MCo-op  •  Add content",browser,985,795);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width-16);
        window.MinWidth=760;
        window.ShowDialog();
        if (browser.Changed && IsLoaded) await Refresh();
    }
}
