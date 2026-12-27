using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MCoop;

public partial class ContentBrowser
{
    private WebView2? view;
    private readonly Dictionary<Uri,WebView2> webResults=new();
    private bool TryShowSite()
    {
        if(PackCatalog.LooksLikeLink(Query.Text)) return false;
        if(source!=PackCatalog.Planet && !(source==PackCatalog.Curse && kind!=ContentKind.Mod)) return false;
        var page=PackCatalog.SearchPage(source,kind,Query.Text);
        if(!webResults.TryGetValue(page,out var ready)) return false;
        foreach(var web in webResults.Values) web.Visibility=web==ready?Visibility.Visible:Visibility.Collapsed;
        view=ready;
        if(ready.CoreWebView2 is {} core) core.IsMuted=false;
        Site.Visibility=Visibility.Visible;
        Native.Visibility=Visibility.Collapsed;
        Downloaded.Visibility=Visibility.Collapsed;
        downloadedPath=null;
        searchPage=page;
        SiteName.Text=page.Host;
        WebBack.IsEnabled=ready.CoreWebView2?.CanGoBack==true;
        State("Browse "+source+" results or open the search in your browser.");
        return true;
    }
    private Uri? searchPage;
    private string? downloadedPath;
    private void CloseWeb()
    {
        foreach(var web in webResults.Values)
        {
            WebSlot.Children.Remove(web);
            web.Dispose();
        }
        webResults.Clear();
        view=null;
    }

    private static bool SiteUrl(string url,out Uri address)
    {
        if (Uri.TryCreate(url,UriKind.Absolute,out var uri) && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="")
        {
            address=uri;
            return true;
        }
        address=null!;
        return false;
    }

    private static bool InternalSite(Uri uri) => uri.Host is "www.planetminecraft.com" or "planetminecraft.com" or
        "www.curseforge.com" or "curseforge.com" or "mediafilez.forgecdn.net" or "edge.forgecdn.net" ||
        uri.Host.EndsWith(".planetminecraft.com",StringComparison.Ordinal);

    private async Task Browse(CancellationToken ct,string? background=null,string? activeSite=null)
    {
        var page=PackCatalog.SearchPage(background??activeSite??source,kind,Query.Text);
        if(background==null)
        {
            Site.Visibility=Visibility.Visible;
            downloadedPath=null;
            searchPage=page;
            SiteName.Text=page.Host;
            WebBack.IsEnabled=false;
            State("Loading "+(activeSite??source)+"…",true);
        }
        try
        {
            var userData=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MCo-op","ContentWeb");
            var browser=new WebView2 { CreationProperties=new CoreWebView2CreationProperties { UserDataFolder=userData } };
            bool Active()=>!ct.IsCancellationRequested && browser==view;
            webResults.Add(page,browser);
            if(background==null) view=browser;
            else browser.Visibility=Visibility.Collapsed;
            WebSlot.Children.Add(browser);
            await browser.EnsureCoreWebView2Async();
            if (ct.IsCancellationRequested) return;
            var core=browser.CoreWebView2;
            if(background!=null) core.IsMuted=!Active();
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreDefaultScriptDialogsEnabled=false;
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NavigationStarting+=(_,e)=>
            {
                if (!SiteUrl(e.Uri,out var uri)) { e.Cancel=true; return; }
                if (InternalSite(uri)) { if(Active()) SiteName.Text=uri.Host; return; }
                e.Cancel=true;
                if (Active() && (e.IsUserInitiated || e.IsRedirected)) SuggestBrowser(uri);
            };
            core.NewWindowRequested+=(_,e)=>
            {
                e.Handled=true;
                if (Active() && e.IsUserInitiated && SiteUrl(e.Uri,out var uri))
                {
                    if (InternalSite(uri)) Dispatcher.InvokeAsync(()=>{ if (Active()) core.Navigate(uri.AbsoluteUri); });
                    else SuggestBrowser(uri);
                }
            };
            core.HistoryChanged+=(_,_)=>{if(Active()) WebBack.IsEnabled=core.CanGoBack;};
            core.NavigationCompleted+=(_,e)=>
            {
                if (!Active() || operation!=null || downloadedPath!=null) return;
                State(e.IsSuccess && e.HttpStatusCode<400 ?
                    "Choose a Java Edition download. Review it here or choose Import file… after downloading." :
                    "If the website needs verification, use Open in browser and then Import file…");
            };
            core.DownloadStarting+=(_,e)=>
            {
                var download=e.DownloadOperation;
                var extension=kind==ContentKind.Mod?".jar":".zip";
                if (!Active() || operation!=null || !e.ResultFilePath.EndsWith(extension,StringComparison.OrdinalIgnoreCase)
                    || download.TotalBytesToReceive>512L<<20)
                {
                    e.Cancel=true;
                    if (Active()) State($"Choose a {extension} file under 512 MB for this category.");
                    return;
                }
                // Leave download handling and safety checks with Edge. The player must
                // separately request and confirm installation of the completed file.
                download.StateChanged+=(_,_)=>{
                    if (!Active() || download.State!=CoreWebView2DownloadState.Completed) return;
                    var file=download.ResultFilePath;
                    if (!File.Exists(file) || !file.EndsWith(extension,StringComparison.OrdinalIgnoreCase)) return;
                    downloadedPath=file;
                    Downloaded.Visibility=Visibility.Visible;
                    State("Downloaded "+Path.GetFileName(file)+". Review before installing.");
                };
            };
            core.Navigate(page.AbsoluteUri);
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if(webResults.Remove(page,out var broken))
            {
                WebSlot.Children.Remove(broken);
                broken.Dispose();
                if(view!=broken) return;
                view=null;
            }
            else if(background!=null) return;
            State("Web view unavailable. Use Open in browser, then Import file…");
            Status.ToolTip=ex.Message;
        }
    }

    private void SuggestBrowser(Uri page)
    {
        searchPage=page;
        SiteName.Text=page.Host;
        State("External link to "+page.Host+". Choose Open in browser to continue.");
    }

    private void ExternalClick(object sender,RoutedEventArgs e)
    {
        if (searchPage==null) return;
        try { Process.Start(new ProcessStartInfo(searchPage.AbsoluteUri) {UseShellExecute=true}); }
        catch (Exception ex) { State(ex.Message); }
    }
    private void WebBackClick(object sender,RoutedEventArgs e)
    {
        if (view?.CanGoBack==true) view.GoBack();
    }
    private async void DownloadedClick(object sender,RoutedEventArgs e)
    {
        if (downloadedPath is {} file) await Add(null,file);
    }
}
