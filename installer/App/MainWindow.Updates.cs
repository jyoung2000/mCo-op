using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace MCoop;

public partial class MainWindow
{
    private readonly GitHubUpdates github = new();
    private UpdateCatalog catalog = UpdateCatalog.Bundled;
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(1) };
    private readonly DispatcherTimer retryTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly HashSet<Profile> waitingForClose = [];

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        retryTimer.Tick += async (_, _) =>
        {
            if (!IsEnabled || installing || launching || scanning != null) return;
            if (waitingForClose.Any(profile => !Installer.InUse(profile))) await Refresh();
        };
        updateTimer.Tick += async (_, _) =>
        {
            if (IsEnabled && !installing && !launching && scanning == null) await Refresh(check: true);
        };
        updateTimer.Start();
        await Refresh(check: true);
        if (IsLoaded && arguments is ["--new-instance", _]) NewInstanceClick(this, new RoutedEventArgs());
    }

    private void WaitForClose(Plan plan)
    {
        if ((!plan.CanAutoRepair && !(AutoInstall && InstallBatch.FirstInstallEligible(plan))) || !Installer.InUse(plan.Profile)) return;
        waitingForClose.Add(plan.Profile);
        retryTimer.Start();
    }

    private string? updateError;
    private string InstallerStatus => updateError!=null ? "Could not check installer updates" :
        catalog.LatestInstaller==null ? "No verified installer release found" :
        catalog.Installer!=null ? $"Installer {catalog.Installer.Version} available" :
        catalog.LatestInstaller < GitHubUpdates.Current ? $"Ahead of stable {catalog.LatestInstaller}" :
        $"Installer {GitHubUpdates.Current} is up to date";

    private async void CheckClick(object sender, RoutedEventArgs e)
    {
        if (installing || launching || scanning!=null) return;
        await Refresh(check:true);
        if (!IsLoaded || updateError=="Canceled") return;
        var surface=new StackPanel { Margin=new Thickness(22) };
        var window=Dialog("MCo-op  •  Updates",new ScrollViewer {
            Content=surface, Background=new SolidColorBrush(Color.FromRgb(36,35,42)),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto },560,415);
        void Line(string text,bool heading=false)
        {
            var block=new TextBlock { Text=text,TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,8) };
            if (heading) block.Style=(Style)FindResource("Title");
            else block.Foreground=Brushes.Wheat;
            surface.Children.Add(block);
        }
        Line("Installer updates",true);
        Line($"Installed   {GitHubUpdates.DisplayVersion}     •     Latest stable   {((updateError==null ? catalog.LatestInstaller : null)?.ToString() ?? "Unknown")}");
        Line(InstallerStatus);
        if (updateError!=null) Line(updateError);
        else
        {
            Line("MCo-op mod",true);
            int count=result.Plans.Count(p=>p.CanUpdate);
            Line(count==0 ? "No newer mod builds found for installed profiles." : $"{count} profile(s) have an update. Choose Update all in the library.");
            Line(string.Join("     •     ",catalog.Mods.GroupBy(m=>m.Game).Select(g=>$"{g.Key}   v{g.Max(m=>m.Version)}")));
        }
        var buttons=new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,10,0,0) };
        var done=new Button { Content="Done", IsCancel=true, MinWidth=95 };
        buttons.Children.Add(done);
        if (updateError==null && catalog.Installer is {} next)
        {
            var apply=new Button { Content=$"Update installer {next.Version}", Margin=new Thickness(8,0,0,0),
                Background=new SolidColorBrush(Color.FromRgb(64,119,44)) };
            apply.Click+=(_,_)=>window.DialogResult=true;
            buttons.Children.Add(apply);
        }
        surface.Children.Add(buttons);
        if (window.ShowDialog()==true) SelfUpdateClick(this,new RoutedEventArgs());
    }

    private async Task CheckGitHub(CancellationToken token)
    {
        updateError=null;
        UpdateStatus.Text = "Checking GitHub for installer and mod updates…";
        try
        {
            catalog = await github.CheckAsync(token);
            var available = catalog.Mods.Select(r => r.Version).Distinct().OrderDescending();
            UpdateStatus.Text = $"{InstallerStatus}  •  MCo-op {string.Join(", ", available)}  •  Checked {DateTime.Now:t}";
        }
        catch (Exception ex)
        {
            updateError=token.IsCancellationRequested ? "Canceled" : ex.Message;
            string mode = catalog == UpdateCatalog.Bundled ? "Bundled builds available" : "Keeping last checked releases";
            UpdateStatus.Text = (token.IsCancellationRequested ? "Check canceled" : "GitHub unavailable") + $"  •  {mode}";
            UpdateStatus.ToolTip = ex.Message;
            if (token.IsCancellationRequested) throw;
            return;
        }
        UpdateStatus.ToolTip = $"Installed {GitHubUpdates.DisplayVersion}  •  Latest stable {catalog.LatestInstaller?.ToString() ?? "unknown"}\n" + string.Join("\n", catalog.Mods.Select(m => $"{m.Game} • {string.Join(" / ", m.Loaders.Keys)} • {m.Version}"));
    }

    private void UpdateButtons()
    {
        bool idle = !installing && !launching && scanning == null;
        int other = BatchProfiles.Count(p => p.SameVersionBuild && !p.NeedsRepair);
        IncludeOther.Visibility = other > 0 ? Visibility.Visible : Visibility.Collapsed;
        IncludeOther.IsEnabled = idle;
        IncludeOther.Content = $"Include same-version builds ({other})";
        var installs = InstallBatch.Targets(BatchProfiles, update: false);
        var updates = InstallBatch.Targets(BatchProfiles, update: true, IncludeOther.IsChecked == true);
        InstallAll.IsEnabled = idle && installs.Length > 0;
        UpdateAll.IsEnabled = idle && updates.Length > 0;
        InstallAll.Content = $"Install all ({installs.Length})";
        UpdateAll.Content = $"Update all ({updates.Length})";
        InstallAll.ToolTip = installs.Length == 0 ? "No compatible new installations." :
            "Install into all ready folders, across all tabs\n" + string.Join("\n", installs.Select(p => p.Profile.Name));
        UpdateAll.ToolTip = updates.Length == 0 ? "No older MCo-op versions found." :
            "Back up and update these profiles across all tabs\n" + string.Join("\n", updates.Select(p => p.Profile.Name));
    }

    private void IncludeOtherChanged(object sender, RoutedEventArgs e) => UpdateButtons();

    private async void InstallAllClick(object sender, RoutedEventArgs e) =>
        await Apply(InstallBatch.Targets(BatchProfiles, update: false));

    private async void UpdateAllClick(object sender, RoutedEventArgs e) =>
        await Apply(InstallBatch.Targets(BatchProfiles, update: true, IncludeOther.IsChecked == true));

    private async void SelfUpdateClick(object sender, RoutedEventArgs e)
    {
        if (installing || scanning != null || catalog.Installer is not {} next) return;
        installing = true;
        Busy(true);
        Message($"Downloading and verifying installer {next.Version}. The installer will restart…");
        try
        {
            await Task.Run(() => github.UpdateInstallerAsync(next, arguments, CancellationToken.None));
            installing = false;
            Close();
        }
        catch (Exception ex)
        {
            installing = false;
            Busy(false);
            Render();
            Message("Installer update failed. Check your connection and folder permissions.");
            MessageBox.Show(this, ex.Message, "Installer update failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
