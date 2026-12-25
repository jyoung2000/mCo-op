using System.Windows;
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

    private async void CheckClick(object sender, RoutedEventArgs e) => await Refresh(check: true);

    private async Task CheckGitHub(CancellationToken token)
    {
        UpdateStatus.Text = "Checking GitHub for installer and mod updates…";
        try
        {
            catalog = await github.CheckAsync(token);
            var available = catalog.Mods.Select(r => r.Version).Distinct().OrderDescending();
            UpdateStatus.Text = $"GitHub checked at {DateTime.Now:t}  •  MCo-op {string.Join(", ", available)}" +
                (catalog.Installer == null ? "  •  Installer up to date" : "  •  Installer update available");
        }
        catch (Exception ex)
        {
            string mode = catalog == UpdateCatalog.Bundled ? "Bundled builds available" : "Keeping last checked releases";
            UpdateStatus.Text = (token.IsCancellationRequested ? "Check canceled" : "GitHub unavailable") + $"  •  {mode}";
            UpdateStatus.ToolTip = ex.Message;
            if (token.IsCancellationRequested) throw;
            return;
        }
        UpdateStatus.ToolTip = string.Join("\n", catalog.Mods.Select(m => $"{m.Game} • {string.Join(" / ", m.Loaders.Keys)} • {m.Version}"));
    }

    private void UpdateButtons()
    {
        bool idle = !installing && !launching && scanning == null;
        int other = IdleProfiles.Count(p => p.SameVersionBuild && !p.NeedsRepair);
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
