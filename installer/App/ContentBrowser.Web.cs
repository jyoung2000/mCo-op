using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MCoop;

public partial class ContentBrowser
{
    private WebView2? view;
    private Uri? searchPage;
    private string? downloadedPath;
    private void CloseWeb()
    {
        if (view==null) return;
        WebSlot.Children.Remove(view);
        view.Dispose();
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

    private async Task Browse(CancellationToken ct)
    {
        Site.Visibility=Visibility.Visible;
        downloadedPath=null;
        var page=PackCatalog.SearchPage(source,kind,Query.Text);
        searchPage=page;
        SiteName.Text=page.Host;
        WebBack.IsEnabled=false;
        State("Loading "+source+"…",true);
        try
        {
            var userData=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MCo-op","ContentWeb");
            var browser=new WebView2 { CreationProperties=new CoreWebView2CreationProperties { UserDataFolder=userData } };
            view=browser;
            WebSlot.Children.Add(browser);
            await browser.EnsureCoreWebView2Async();
            if (ct.IsCancellationRequested) return;
            var core=browser.CoreWebView2;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreDefaultScriptDialogsEnabled=false;
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NavigationStarting+=(_,e)=>
            {
                if (!SiteUrl(e.Uri,out var uri)) { e.Cancel=true; return; }
                if (InternalSite(uri)) { SiteName.Text=uri.Host; return; }
                e.Cancel=true;
                if (e.IsUserInitiated || e.IsRedirected) SuggestBrowser(uri);
            };
            core.NewWindowRequested+=(_,e)=>
            {
                e.Handled=true;
                if (!ct.IsCancellationRequested && e.IsUserInitiated && SiteUrl(e.Uri,out var uri))
                {
                    if (InternalSite(uri)) Dispatcher.InvokeAsync(()=>{ if (!ct.IsCancellationRequested) core.Navigate(uri.AbsoluteUri); });
                    else SuggestBrowser(uri);
                }
            };
            core.HistoryChanged+=(_,_)=>{if(!ct.IsCancellationRequested) WebBack.IsEnabled=core.CanGoBack;};
            core.NavigationCompleted+=(_,e)=>
            {
                if (ct.IsCancellationRequested || operation!=null || downloadedPath!=null) return;
                State(e.IsSuccess && e.HttpStatusCode<400 ?
                    "Choose a Java Edition download. Review it here or choose Import file… after downloading." :
                    "If the website needs verification, use Open in browser and then Import file…");
            };
            core.DownloadStarting+=(_,e)=>
            {
                var download=e.DownloadOperation;
                var extension=kind==ContentKind.Mod?".jar":".zip";
                if (ct.IsCancellationRequested || operation!=null || !e.ResultFilePath.EndsWith(extension,StringComparison.OrdinalIgnoreCase)
                    || download.TotalBytesToReceive>512L<<20)
                {
                    e.Cancel=true;
                    if (!ct.IsCancellationRequested) State($"Choose a {extension} file under 512 MB for this category.");
                    return;
                }
                // Leave download handling and safety checks with Edge. The player must
                // separately request and confirm installation of the completed file.
                download.StateChanged+=(_,_)=>{
                    if (ct.IsCancellationRequested || download.State!=CoreWebView2DownloadState.Completed) return;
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
            CloseWeb();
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
