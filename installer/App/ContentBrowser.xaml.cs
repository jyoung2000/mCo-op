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
    private Profile[] ModTargets=>kind==ContentKind.Mod && loaderId==null && PackTargets.Length==0
        ? OtherInstances.Where(p=>p.Game==profile.Game && p.Loader is "Fabric" or "NeoForge" or "Forge" or "Cleanroom")
            .Prepend(profile).DistinctBy(p=>p.Loader).ToArray() : [profile];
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
        kind!=ContentKind.Mod && NativeSource ? [profile,..extras] : [profile];
    private bool Multiple=>ActiveTargets.Length>1;

    private void TargetHeading()
    {
        Heading.Text=Multiple?$"{ActiveTargets.Length} Minecraft versions":profile.Name;
        Location.Text=Multiple?"Minecraft "+string.Join("  •  ",ActiveTargets.Select(t=>t.Game))+"   /   Review each release before installing"
            :$"Minecraft {profile.Game}  •  {profile.Loader}  /  {PackCatalog.DirectoryName(kind)}";
        Local.IsEnabled=Installed.IsEnabled=!Multiple;
        if(PackTargets.Length>0) Cf.IsEnabled=Pm.IsEnabled=!Multiple;
    }

    private void ExtraVersions()
    {
        MoreVersions.Children.Clear();
        MoreVersions.Visibility=Visibility.Collapsed;
        if(kind==ContentKind.Mod || !NativeSource || OtherInstances.Length==0) { extras.Clear(); return; }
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
    public ContentBrowser(Profile p,string[] scanRoots,ContentKind? initial = null,bool loaderOnly = false)
    {
        InitializeComponent();
        profile=p;
        roots=scanRoots;
        Heading.Text=p.Name;
        bool modded=p.Loader is "Fabric" or "Forge" or "NeoForge" or "Cleanroom";
        Mods.IsEnabled=Shaders.IsEnabled=modded;
        kind=modded?ContentKind.Mod:ContentKind.ResourcePack;
        if (initial != null) kind=initial.Value;
        if (loaderOnly)
        {
            source=PackCatalog.MR;
            loaderId=p.Loader=="Forge" ? "GchcoXML" : "YL57xq9U";
            Query.Text=p.Loader=="Forge" ? "Oculus" : "Iris";
        }
        if (!modded) Mods.ToolTip=Shaders.ToolTip="Choose a supported modded profile for mods and shaders.";
        Loaded+=async (_,_)=>{
            OwnerWindow.Closing+=(_,e)=>
            {
                if (operation!=null) { e.Cancel=true; operation.Cancel(); return; }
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
            ContentKind.Shader=>"Shader version",
            ContentKind.ResourcePack=>"Texture pack version",
            _=>"Mod version"
        };
        GameLabel.Text="Minecraft "+profile.Game;
        Location.ToolTip=Path.Combine(profile.Folder,PackCatalog.DirectoryName(kind));
        Mods.Background=kind==ContentKind.Mod?selected:Brushes.DimGray;
        Shaders.Background=kind==ContentKind.Shader?selected:Brushes.DimGray;
        Packs.Background=kind==ContentKind.ResourcePack?selected:Brushes.DimGray;
        Every.Background=source==PackCatalog.AllSources?selected:Brushes.DimGray;
        if(kind==ContentKind.Mod && ModTargets.Length>1 && source!=PackCatalog.Planet)
            Location.Text="Minecraft "+profile.Game+"   •   "+string.Join(" / ",ModTargets.Select(t=>t.Loader));
        Mr.Background=source==PackCatalog.MR?active:Brushes.DimGray;
        Cf.Background=source==PackCatalog.Curse?active:Brushes.DimGray;
        Pm.Background=source==PackCatalog.Planet?active:Brushes.DimGray;
        Installed.Background=Files.IsVisible?active:Brushes.DimGray;
        Hint.Text=kind switch
        {
            ContentKind.Mod=>"Only install mods you trust. Mods run code when Minecraft starts. Required downloads are listed before installation.",
            ContentKind.Shader=>"Use a compatible shader loader. Select the installed shader in Minecraft’s video settings.",
            _=>"Enable the installed pack in Minecraft under Options → Resource Packs."
        };
        FindLoader.Visibility=PackTargets.Length==0 && kind==ContentKind.Shader && profile.Game!="1.12.2" ? Visibility.Visible : Visibility.Collapsed;
        FindLoader.Content=profile.Loader=="Forge"?"Find Oculus":"Find Iris";
        Install.Content=kind switch { ContentKind.Mod=>"Install mod",ContentKind.Shader=>"Install shader",_=>"Install resource pack" };
    }

    private async void LoaderClick(object sender,RoutedEventArgs e)
    {
        kind=ContentKind.Mod;
        source=PackCatalog.MR;
        Query.Text=profile.Loader=="Forge"?"Oculus":"Iris";
        await Fetch();
    }
    private async void KindClick(object sender,RoutedEventArgs e)
    {
        loaderId=null;
        kind=sender==Mods?ContentKind.Mod:sender==Shaders?ContentKind.Shader:ContentKind.ResourcePack;
        if (Files.IsVisible) ShowFiles();
        else await Fetch();
    }
    private async void SourceClick(object sender,RoutedEventArgs e)
    {
        loaderId=null;
        source=sender==Every?PackCatalog.AllSources:sender==Mr?PackCatalog.MR:sender==Cf?PackCatalog.Curse:PackCatalog.Planet;
        if(TryShowSite()) { details.Cancel(); Highlight(); return; }
        await Fetch();
    }
    private async void QueryKey(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.Enter) { e.Handled=true; await Fetch(); }
    }
    private async void SearchClick(object sender,RoutedEventArgs e)=>await Fetch();

    private void Reset()
    {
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
        if (source==PackCatalog.Planet || source==PackCatalog.Curse && kind!=ContentKind.Mod)
        {
            await Browse(ct);
            return;
        }
        Native.Visibility=Visibility.Visible;
        State($"Searching {source}…",true);
        try
        {
            var results=new SearchResults(Listing,Counts,catalog,art,ct);
            if(source==PackCatalog.AllSources)
            {
                if(!string.IsNullOrWhiteSpace(Query.Text) && !Multiple)
                {
                    _=Browse(ct,PackCatalog.Planet);
                    if(kind!=ContentKind.Mod) _=Browse(ct,PackCatalog.Curse);
                }
                await catalog.SearchAcross(Query.Text,results.Show,ct,profile,kind,ModTargets);
                if(!ct.IsCancellationRequested && !Multiple)
                    Counts.Text+=(kind==ContentKind.Mod?"   •   Web tab    Planet Minecraft":"   •   Web tabs    CurseForge / Planet Minecraft");
            }
            else
            {
                var items=loaderId==null ? await catalog.SearchContent(profile,kind,source,Query.Text,ct,ModTargets)
                    : new List<Pack> { new(PackCatalog.MR,loaderId,Query.Text,"Shader loader for "+profile.Loader,"",0,default) };
                results.Show(new(items.ToArray(),[],[]));
            }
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
        if(kind!=ContentKind.Mod) _=LoadGallery(row.Item,ct);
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
            var groups=await Task.WhenAll(targets.Select(async target=>{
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
            if(matches[0].Loader!=profile.Loader)
            {
                Versions.IsEnabled=true;
                Versions.Content="Choose another loader  ▼";
                State("No verified file for "+profile.Loader+". Choose another installed loader to switch instances.");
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
        var label=ModTargets.Length>1?file.Loader+"  •  "+file.Display:file.Display;
        Versions.Content=(label.Length>32?label[..30]+"…":label)+"  ▼";
        Versions.ToolTip=$"{ReleaseLabel.Text}  {file.Display}\nMinecraft {file.Game}";
        FileNameText.Text=file.Filename;
        if(file.Loader!=profile.Loader)
        {
            var dest=ModTargets.First(t=>t.Loader==file.Loader);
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
        foreach (var f in releases.GroupBy(r=>r.Loader).SelectMany(group=>group.Select((value,index)=>(value,index)))
            .OrderBy(entry=>entry.index).Select(entry=>entry.value))
        {
            var label=ModTargets.Length>1?f.Loader+"   •   "+f.Display:f.Display;
            var item=new MenuItem { Header=(f==choice?"✓  ":"   ")+label, Foreground=f==choice?Brushes.LightGreen:Brushes.White,Style=(Style)FindResource("ProfileAction"),ToolTip=$"{ReleaseLabel.Text}  {f.Label}\nMinecraft {f.Game}\n{f.Filename}" };
            System.Windows.Automation.AutomationProperties.SetName(item,label);
            item.Click+=(_,_)=>Choose(f);
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }

    private void InstalledClick(object sender,RoutedEventArgs e)=>ShowFiles();
    private void ShowFiles()
    {
        Reset();
        Files.Visibility=Visibility.Visible;
        Highlight();
        try
        {
            var files=PackCatalog.InstalledContent(profile,kind);
            FileList.ItemsSource=files;
            State($"{files.Length} installed  •  Choose a provider to find more.");
        }
        catch (Exception ex) { FileList.ItemsSource=null; State(ex.Message); }
    }
    private void FolderClick(object sender,RoutedEventArgs e)
    {
        try
        {
            var dir=PackCatalog.ContentDirectory(profile,kind);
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
        using var cts=new CancellationTokenSource();
        operation=cts;
        MoreVersions.IsEnabled=Sources.IsEnabled=Kinds.IsEnabled=Native.IsEnabled=Local.IsEnabled=Installed.IsEnabled=Site.IsEnabled=Downloaded.IsEnabled=false;
        Done.Content="Cancel";
        try
        {
            var destination=selectedFile is {Kind:ContentKind.Mod} ?
                ModTargets.First(t=>t.Loader==selectedFile.Loader && t.Game==selectedFile.Game) : profile;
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
            if (!Confirm(list,warning,destination)) { State("Installation canceled."); return; }
            var progress=new Progress<string>(s=>{if(operation==cts) State(s,true);});
            var result=await Task.Run(()=>local==null?
                catalog.InstallContent(destination,roots,batch,progress,cts.Token):
                catalog.ImportContent(profile,roots,kind,local,cts.Token));
            Changed|=result.Length!=0;
            if(kind!=ContentKind.Mod)
            {
                InstalledPacks.Clear();
                InstalledPacks[profile]=selectedFile?.Filename ?? Path.GetFileName(local)!;
            }
            if (selectedFile!=null && kind!=ContentKind.Mod && Scene.Source is System.Windows.Media.Imaging.BitmapSource image)
                await KeepPreview(profile,kind,selectedFile.Filename,image);
            foreach(var (target,file) in extra)
            {
                await Task.Run(()=>catalog.InstallContent(target,roots,[file],progress,cts.Token));
                InstalledPacks[target]=file.Filename;
                Changed=true;
                if(Scene.Source is System.Windows.Media.Imaging.BitmapSource preview)
                    await KeepPreview(target,kind,file.Filename,preview);
            }
            string next=kind switch { ContentKind.Mod=>"Start Minecraft to load the mod.",
                ContentKind.Shader=>"Enable it in your shader loader’s video settings.",_=>"Enable it in Options → Resource Packs." };
            State(Multiple?$"Installed compatible releases for {InstalledPacks.Count} Minecraft versions.":result.Length==0?"Already installed. No files changed.":$"Installed {result.Length} file(s) in {destination.Name}. {next}");
            Downloaded.Visibility=Visibility.Collapsed;
            if (Files.IsVisible) FileList.ItemsSource=PackCatalog.InstalledContent(profile,kind);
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
        var window=Dialog("MCo-op  •  Add content",browser,975,720);
        window.Width=Math.Min(window.Width,SystemParameters.WorkArea.Width-16);
        window.MinWidth=760;
        window.ShowDialog();
        if (browser.Changed && IsLoaded) await Refresh();
    }
}
