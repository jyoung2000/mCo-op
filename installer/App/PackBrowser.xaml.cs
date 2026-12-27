using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MCoop;

internal sealed class CatalogResult(Pack pack) : INotifyPropertyChanged
{
    public Pack Item { get; } = pack;
    public string Byline => Item.Downloads==0 ? Item.Source : $"{Item.Source}   •   {Item.Downloads:N0} installs";
    public ImageSource Art { get; private set; } = PixelArt.Panorama(pack.Name);
    public byte[]? Cover { get; private set; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public void SetIcon(BitmapSource art)
    {
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(art));
        using var data=new MemoryStream();
        encoder.Save(data);
        Cover=data.ToArray();
        Art=art;
        PropertyChanged?.Invoke(this,new(nameof(Art)));
    }

    internal async Task LoadArt(PackCatalog catalog,SemaphoreSlim artwork,CancellationToken token)
    {
        if (string.IsNullOrEmpty(Item.Icon)) return;
        try
        {
            await artwork.WaitAsync(token);
            try
            {
                var bytes=await catalog.Artwork(Item,token);
                var art=await Task.Run(()=>PixelArt.Decode(bytes),token);
                if (!token.IsCancellationRequested && art!=null) SetIcon(art);
            }
            finally { artwork.Release(); }
        }
        catch (Exception) { /* The landscape stays visible when a provider has no Windows-decodable image. */ }
    }

}

public partial class PackBrowser : UserControl
{
    private readonly PackCatalog catalog = new();
    private readonly SemaphoreSlim artwork = new(4);
    private readonly CatalogFilters filters=new(PrismInstances.Modded.Select(t=>t.Game),
        PrismInstances.Modded.Select(t=>t.Loader),[PackCatalog.MR,PackCatalog.Curse,PackCatalog.Ftb,PackCatalog.Technic]);
    private readonly Dictionary<(string,string),List<PackBuild>> verified=new();
    private CancellationTokenSource search = new(), details = new();
    private CancellationTokenSource? operation;
    private List<PackBuild> builds = [];
    private PackBuild? selection;
    private Window ParentWindow => Window.GetWindow(this);
    public string? Created { get; private set; }
    public PackBuild? Import { get; private set; }
    public PackBrowser(string initial="",bool linkMode=false)
    {
        InitializeComponent();
        FilterHost.Content=filters;
        filters.Search+=async ()=>await Fetch();
        filters.Changed+=Schedule;
        Term.Text=initial;
        Term.TextChanged+=(_,_)=>Schedule();
        Term.TextChanged+=(_,_)=>Search.Content=PackCatalog.LooksLikeLink(Term.Text)?"Open link":"Search";
        Search.Content=PackCatalog.LooksLikeLink(initial)?"Open link":"Search";
        Loaded += async (_,_) =>
        {
            ParentWindow.Closing += (_,args) =>
            {
                if (operation!=null) { args.Cancel=true; operation.Cancel(); return; }
                filters.Stop();
                search.Cancel();
                details.Cancel();
            };
            Term.Focus();
            if (linkMode && initial.Length==0)
            {
                State("Paste a project or version link above and press Enter.");
                return;
            }
            await Fetch();
        };
    }

    private void State(string message,bool loading=false)
    {
        Status.Text=message;
        Status.ToolTip=message;
        ProgressBar.Visibility=loading?Visibility.Visible:Visibility.Hidden;
    }
    private async void ProviderClick(object sender,RoutedEventArgs e)
    {
        filters.Set("Sources",sender==Every?null:sender==Feed?PackCatalog.Ftb:sender==Curse?PackCatalog.Curse:
            sender==Tech?PackCatalog.Technic:PackCatalog.MR);
        if (PackCatalog.LooksLikeLink(Term.Text)) Term.Clear();
        await Fetch();
    }
    private async void SearchClick(object sender,RoutedEventArgs e) => await Fetch();
    private async void SearchKey(object sender,KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled=true; await Fetch(); }
    }
    private void Highlight()
    {
        var sources=filters.Sources;
        Every.Background=sources.Length==4?Brushes.SeaGreen:Brushes.DimGray;
        foreach(var (button,key) in new[]{(Modrinth,PackCatalog.MR),(Feed,PackCatalog.Ftb),(Curse,PackCatalog.Curse),(Tech,PackCatalog.Technic)})
            button.Background=sources.Length<4 && sources.Contains(key)?Brushes.SeaGreen:Brushes.DimGray;
    }

    private void Schedule()
    {
        if(!IsLoaded || operation!=null) return;
        search.Cancel();
        details.Cancel();
        selection=null;
        Listing.ItemsSource=null;
        Versions.IsEnabled=Install.IsEnabled=false;
        Chosen.Text="Choose a modpack";
        Summary.Text=PackWarning.Text="";
        UseRuntime.Visibility=Visibility.Collapsed;
        TitleBox.Clear();
        Versions.Content="Select a pack";
        Counts.Text="";
        Highlight();
        State("Updating results…",true);
        filters.Schedule();
    }

    private async Task Fetch()
    {
        filters.Stop();
        if (operation!=null) return;
        search.Cancel();
        details.Cancel();
        search=new();
        var token=search.Token;
        Highlight();
        selection=null;
        PackWarning.Text="";
        UseRuntime.Visibility=Visibility.Collapsed;
        Counts.Text="";
        Listing.ItemsSource=null;
        Install.IsEnabled=Versions.IsEnabled=false;
        Chosen.Text="Choose a modpack";
        Summary.Text="Only supported versions can be installed.";
        TitleBox.Clear();
        Versions.Content="Select a pack";
        bool link=PackCatalog.LooksLikeLink(Term.Text);
        verified.Clear();
        if(!link && (filters.Games.Length==0 || filters.Loaders.Length==0 || filters.Sources.Length==0))
        {
            State("Check at least one Minecraft version, loader and source, or reset the filters.");
            return;
        }
        if(!link && !PrismInstances.Modded.Any(t=>filters.Games.Contains(t.Game) && filters.Loaders.Contains(t.Loader)))
        {
            State("No supported Minecraft and loader combination. Change the filters or reset.");
            return;
        }
        State(link?"Checking the modpack link…":"Searching selected sources…",true);
        try
        {
            var results=new SearchResults(Listing,Counts,catalog,artwork,token);
            async Task<bool> Match(Pack pack,CancellationToken ct)
            {
                var builds=await catalog.Versions(pack,ct);
                ct.ThrowIfCancellationRequested();
                var matches=builds.Where(filters.Accepts).ToList();
                if(matches.Count==0) return false;
                verified[(pack.Source,pack.Id)]=matches;
                return true;
            }
            await catalog.SearchAcross(Term.Text,results.Show,token,includedSources:filters.Sources,
                compatible:filters.Narrowed && !link?Match:null);
            if(!token.IsCancellationRequested && Listing.Items.Count==0)
                State("No results. Try another search or provider.");
        }
        catch (Exception ex) { if (!token.IsCancellationRequested) State(link?$"Could not open the pack link. {ex.Message}":$"Search failed. {ex.Message}"); }
    }
    private async void Pick(object sender,SelectionChangedEventArgs e)
    {
        if (operation!=null || Listing.SelectedItem is not CatalogResult current) return;
        details.Cancel();
        details=new();
        var token=details.Token;
        var pack=current.Item;
        UseRuntime.Visibility=Visibility.Collapsed;
        PackWarning.Text="";
        Chosen.Text=pack.Name;
        Summary.Text=pack.Summary;
        Summary.ToolTip=pack.Summary;
        var name=Regex.Replace(pack.Name,@"[^\p{L}\p{N} ._()\-]"," ").Trim();
        name=Regex.Replace(name,@"^[^\p{L}\p{N}]+","");
        TitleBox.Text=name[..Math.Min(name.Length,56)].TrimEnd(' ','.');
        selection=null;
        Install.IsEnabled=Versions.IsEnabled=false;
        Versions.Content="Checking versions…";
        State("Looking for a supported release…",true);
        try
        {
            var options=verified.TryGetValue((pack.Source,pack.Id),out var found)
                ? found : await catalog.Versions(pack,token);
            if (token.IsCancellationRequested) return;
            builds=options;
            if (options.Count==0)
            {
                Versions.Content="No supported version";
                State("MCo-op does not support this pack’s loader and Minecraft version.");
                return;
            }
            Choose(options[0]);
            State($"{options.Count} compatible releases  •  Select the version to change it.");
        }
        catch(Exception ex) { if (!token.IsCancellationRequested) { State(ex.Message); Versions.Content="Unavailable"; } }
    }
    private void Choose(PackBuild option)
    {
        selection=option;
        UseRuntime.Visibility=Visibility.Collapsed;
        PackWarning.Text=option.Game=="1.12.2" ? "Forge 1.12.2 can conflict with MixinBooter or UniMixins. Check the instance card before play." : "";
        var name=option.Label;
        Versions.Content=(name.Length>34 ? name[..32]+"…" : name)+"  ▼";
        Versions.ToolTip=name;
        Versions.IsEnabled=Install.IsEnabled=true;
    }
    private void VersionClick(object sender,RoutedEventArgs e)
    {
        var menu=new ContextMenu { MaxHeight=365,PlacementTarget=Versions,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
            MinWidth=Versions.ActualWidth,Background=new SolidColorBrush(Color.FromRgb(22,35,45)),BorderBrush=Brushes.SlateGray };
        foreach(var option in builds)
        {
            var item=new MenuItem { Header=(option==selection?"✓  ":"   ")+option.Label, Foreground=option==selection?Brushes.LightGreen:Brushes.White, Style=(Style)FindResource("ProfileAction") };
            System.Windows.Automation.AutomationProperties.SetName(item,option.Label);
            item.Click+=(_,_)=>Choose(option);
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
    }
    private void CloseClick(object sender,RoutedEventArgs e)
    {
        if (operation!=null) { operation.Cancel(); State("Canceling and cleaning up…",true); }
        else ParentWindow.Close();
    }

    private void RuntimeClick(object sender,RoutedEventArgs e)
    {
        if (selection?.Pack.Source!=PackCatalog.Curse || operation!=null) return;
        Import=selection;
        ParentWindow.Close();
    }

    private async void InstallClick(object sender,RoutedEventArgs e)
    {
        if (operation!=null || selection is not {} selected || Listing.SelectedItem is not CatalogResult row) return;
        var name=TitleBox.Text.Trim();
        if (name=="") { State("Enter a name for the new instance."); return; }
        using var cts=new CancellationTokenSource();
        operation=cts;
        var cover=row.Cover;
        FilterHost.IsEnabled=Install.IsEnabled=Versions.IsEnabled=TitleBox.IsEnabled=Providers.IsEnabled=
            Term.IsEnabled=Search.IsEnabled=Listing.IsEnabled=false;
        UseRuntime.Visibility=Visibility.Collapsed;
        CloseButton.Content="Cancel";
        var progress=new Progress<string>(text=> { if (operation==cts && !cts.IsCancellationRequested) State(text,true); });
        try
        {
            Created=await Task.Run(()=>catalog.Install(selected,IntegratedPrism.Default.Library,name,progress,cts.Token,cover));
        }
        catch(OperationCanceledException) when (cts.IsCancellationRequested) { State("Installation canceled. No instance was added."); }
        catch(Exception ex) when (selected.Pack.Source==PackCatalog.Curse && (ex is System.Net.Http.HttpRequestException
            { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.NotFound }
            || ex is PackCatalog.RestrictedFileException))
        {
            UseRuntime.Visibility=Visibility.Visible;
            State("CurseForge requires an additional download step. Use the included importer, then return to Instances for automatic MCo-op setup.");
        }
        catch(Exception ex) { State($"Installation failed. {ex.Message}"); }
        finally
        {
            operation=null;
            FilterHost.IsEnabled=Install.IsEnabled=Versions.IsEnabled=TitleBox.IsEnabled=Providers.IsEnabled=
                Term.IsEnabled=Search.IsEnabled=Listing.IsEnabled=true;
            CloseButton.Content="Done";
        }
        if (Created!=null) ParentWindow.Close();
    }
}

public partial class MainWindow
{
    private async void ProfileSearchKey(object sender,KeyEventArgs e)
    {
        if (e.Key!=Key.Enter || string.IsNullOrWhiteSpace(ProfileSearch.Text)) return;
        e.Handled=true;
        await ShowPacks(PackCatalog.LooksLikeLink(ProfileSearch.Text),true);
    }
    private async Task ShowPacks(bool linkMode,bool useQuery=false)
    {
        if (installing || launching || scanning!=null) return;
        bool link=PackCatalog.LooksLikeLink(ProfileSearch.Text);
        var browser=new PackBrowser(link || useQuery?ProfileSearch.Text.Trim():"",linkMode);
        var window=Dialog("MCo-op  •  Modpacks",browser,965,780);
        window.MinWidth=770;
        window.Width=Math.Max(770,Math.Min(window.Width,SystemParameters.WorkArea.Width-16));
        window.ShowDialog();
        if (browser.Import is {} import)
        {
            filter="All";
            ProfileSearch.Clear();
            await OpenIntegrated(null,import);
            return;
        }
        if (browser.Created is not {} created)
        {
            if (link) ProfileSearch.Clear();
            return;
        }
        filter="All";
        added.Add(created);
        excludedGames.Clear();
        ProfileSearch.Text=Path.GetFileName(created);
        await Refresh();
        Message($"Installed {ProfileSearch.Text} with MCo-op. Choose Launch to play.");
    }
}
