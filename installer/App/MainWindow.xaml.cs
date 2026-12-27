using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace MCoop;

public partial class MainWindow : Window
{
    private readonly HashSet<string> added = new(StringComparer.OrdinalIgnoreCase);
    private ScanResult result = new([], []);
    private string filter = "All";
    private CancellationTokenSource? scanning;
    private bool installing;
    private bool launching;
    private string? lastLaunch;
    private long lastLaunchTime;
    private string lastReport = "";
    private readonly string[] arguments = Environment.GetCommandLineArgs().Skip(1).ToArray();
    private bool AutoInstall => !arguments.Contains("--manual-install");
    private string[] Roots { get; set; } = [];

    private sealed record Row(Plan Plan, Run? Session)
    {
        private Profile Profile => Plan.Profile;
        public ImageSource Icon { get; } = PixelArt.IconFor(Plan.Profile);
        public ImageSource Scene { get; } = PixelArt.Panorama(Plan.Profile.Name);
        public string Tagline => Session != null ? "In use" : Managed ? "Bedrock LAN" : Profile.Loader;
        public string Badge => Session != null ? "#406C89" : Managed ? "#216D51" : Profile.Loader switch
        {
            "Fabric" => "#76537E", "NeoForge" => "#98552F", "Forge" => "#3B567F", _ => "#4F6451"
        };
        public string Name => Profile.Name;
        public string Version => $"MC {Profile.Game}";
        public bool BuiltIn => IntegratedPrism.Default.Owns(Profile);
        private string LauncherName => BuiltIn ? "MCo-op library" : Profile.Launcher;
        public string Requirements => $"{LauncherName}   •   {Profile.Loader} {Profile.Version}" +
            (Release.For(Profile) is {} r ? $"   •   Java {r.Java}" : "");
        public string Folder => Profile.Folder;
        public bool Managed { get; } = Installer.SupportsBedrock(Plan.Profile) && Installer.BedrockManaged(Plan.Profile);
        public string Detail => Session?.Detail ?? Plan.Detail + (Managed ? " • Bedrock tools installed" : "");
        public string Action => Plan.Action;
        public Phase? Snapshot { get; } = Session?.Phase;
        public string GameAction => Snapshot switch
        {
            Phase.Waiting => "Cancel wait", Phase.Running => "Stop", Phase.Stalled => "Force quit",
            Phase.Closing => "Stopping…", _ => "Closing…"
        };
        public string GameColor => Snapshot switch
        {
            Phase.Running => "#9F4138", Phase.Stalled => "#A22A26", _ => "#585965"
        };
        public string GameHint => Snapshot switch
        {
            Phase.Waiting => "Stop watching startup. The game can still launch.",
            Phase.Running => $"Ask Minecraft to save and close {Name} (PID {Session?.Game?.Id})",
            Phase.Stalled => "Force quit only this game. Unsaved progress may be lost.",
            _ => Detail
        };
        public bool CanControl => Snapshot is Phase.Waiting or Phase.Running or Phase.Stalled;
        public string GameName => $"{GameAction} · {Name}";
        public Visibility GameVisibility => Session == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility LaunchVisibility => (Plan.HasMod || Plan.CanLaunch) && Session == null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility OptionsVisibility => (Plan.HasMod || BuiltIn) && Session == null ? Visibility.Visible : Visibility.Collapsed;
        public string ContentName => $"Add content · {Name}";
        public bool CanAddContent => Session==null && !Plan.SharedFolder && Profile.SetupIssue==null;
        public string OptionsName => $"Manage MCo-op · {Name}";
        public Visibility FileVisibility => Session != null || (Plan.State == State.Different && !Plan.NeedsRepair) || (Plan.CanLaunch && !Plan.CanInstall)
            ? Visibility.Collapsed : Visibility.Visible;
        public int FileWidth => Plan.HasMod && Plan.CanInstall ? 80 : 130;
        public string LaunchName => $"Launch · {Name}";
        public string LaunchHint => Plan.CanLaunch ? $"Play {Name} with {LauncherName}\n{Folder}" : Detail;
        public string Accessible => $"{Action} · {Name}";
        public bool Active => Plan.CanInstall;
        public string Hint => Active ? $"{(Plan.Previous == null ? "Install" : "Back up and replace")} in {Profile.Mods}\n{string.Join("\n", Plan.Files.Select(f => f.Name))}" : Detail;
        public string Tone => Plan.State switch
        {
            State.Update => "#94CEFF",
            _ when Detail.Contains("Mixin conflict") => "#FFCA88",
            State.Blocked or State.Different => "#FFCA88",
            State.Installed => "#88EADA",
            _ => "#B5E882"
        };
        public string ButtonColor => Plan.State switch
        {
            State.Update => "#426590",
            State.Ready => "#437829",
            State.Installed => "#286453",
            _ => "#52545E"
        };
        public override string ToString() => $"{Name}, Minecraft {Version}, {Detail}";
    }

    public MainWindow()
    {
        InitializeComponent();
        ConfigureHost();
        Title = $"MCo-op Launcher {GitHubUpdates.DisplayVersion}";
        VersionBadge.Text = $"LAUNCHER {GitHubUpdates.DisplayVersion}  •  MOD {Release.All.Single(r => r.Game == "26.3").Version}";
        EmptyIcon.Source = PixelArt.Block("26.3");
        if (!AutoInstall) AutoNotice.Text = "Manual installation • Choose the profiles you want to set up.";
        Background = PixelArt.Dirt();
        Scenery.Source = PixelArt.Landscape();
        Logo.Source = PixelArt.Logo();
        Icon = PixelArt.Block("26.3");
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 24);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 24);
    }

    private async void ScanClick(object sender, RoutedEventArgs e)
    {
        if (scanning != null) scanning.Cancel();
        else await Refresh();
    }

    private void Busy(bool busy)
    {
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        All.IsEnabled = Ready.IsEnabled = Installed.IsEnabled = Incompatible.IsEnabled = !busy;
        CheckUpdates.IsEnabled = SelfUpdate.IsEnabled = Cards.IsEnabled = Add.IsEnabled = Report.IsEnabled = !busy;
        VersionFilters.IsEnabled = TweakButton.IsEnabled = FriendsSetup.IsEnabled = OpenLibrary.IsEnabled = NewInstance.IsEnabled = ProfileSearch.IsEnabled = !busy;
        InstallAll.IsEnabled = UpdateAll.IsEnabled = IncludeOther.IsEnabled = false;
        Rescan.IsEnabled = !installing && !launching;
        Rescan.Content = scanning != null ? "Cancel" : "Rescan";
    }

    private void Message(string text)
    {
        Status.Text = text;
        Status.ToolTip = text;
    }

    private async Task Refresh(bool check = false, string? manual = null, bool searchDrives = false)
    {
        using var cts = new CancellationTokenSource();
        scanning = cts;
        Busy(true);
        IncludeOther.IsChecked = false;
        Summary.Text = "Searching launcher folders…";
        Message("Checking profiles and mod files…");
        var progress = new Progress<string>(s => { if (scanning == cts) Message(s); });
        try
        {
            if (check) await CheckGitHub(cts.Token);
            var defaults = arguments is ["--folder", var root, ..] ? [root] :
                await Task.Run(() => Scanner.Defaults().ToArray(), cts.Token);
            var roots = defaults.Union(added, StringComparer.OrdinalIgnoreCase).ToArray();
            string[] discovered = [];
            if (searchDrives)
            {
                discovered = await Task.Run(() => Scanner.FindLaunchers(Scanner.LocalDrives(), cts.Token, progress));
                roots = roots.Union(discovered, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            result = await Task.Run(() => Scanner.Scan(roots, cts.Token, progress, catalog: catalog));
            Roots = roots;
            added.UnionWith(discovered);
            var idle = IdleProfiles.ToArray();
            var repairs = await Task.Run(() => InstallBatch.Automatic(idle,AutoInstall),cts.Token);
            bool includesNew = repairs.Any(p => p.IsNewInstall);
            retryTimer.Stop();
            waitingForClose.Clear();
            if (AutoInstall)
                foreach (var p in idle.Where(p=>p.IsNewInstall && Installer.InUse(p.Profile)))
                    WaitForClose(p);
            int repaired = 0;
            if (repairs.Length > 0)
            {
                cts.Token.ThrowIfCancellationRequested();
                installing = true;
                Busy(true);
                Rescan.Content = "Rescan";
                Render();
                Message($"Setting up {repairs.Length} MCo-op profile(s)…");
                var outcomes = await Task.Run(() => InstallBatch.RunAsync(repairs, roots, catalog, github, progress));
                repaired = outcomes.Count(o => o.Error == null);
                lastReport = (includesNew ? "Automatic setup\n" : "Automatic repair\n") + string.Join("\n", outcomes.Select(o =>
                    $"{o.Before.Profile.Name} — {o.Error ?? (o.Before.IsNewInstall ? "Installed" : "Repaired")}\n{o.Before.Profile.Mods}" +
                    (o.Backup == null ? "" : $"\nBackup: {o.Backup}"))) + "\n\n";
                result = await Task.Run(() => Scanner.Scan(roots, catalog: catalog));
                foreach (var failure in outcomes.Where(o => o.Error != null))
                {
                    int index = result.Plans.FindIndex(p => p.Profile == failure.Before.Profile && (p.NeedsRepair || p.IsNewInstall));
                    if (index < 0) continue;
                    var plan = result.Plans[index];
                    WaitForClose(plan);
                    result.Plans[index] = plan with { Detail = waitingForClose.Contains(plan.Profile)
                        ? "Close Minecraft to finish automatic setup." : $"Setup pending. {failure.Error}" };
                }
            }
            string summary = $"{result.Plans.Count} profiles checked";
            if (result.Notices.Count != 0) summary += $"  •  {result.Notices.Count} scan notices";
            if (manual != null)
            {
                bool here = result.Plans.Any(p => ContainsPath(manual, p.Profile.Folder) || ContainsPath(p.Profile.Folder, manual));
                summary = here ? $"Added {manual}" : $"No profile matched {manual}. Check Scan details.";
            }
            if (repairs.Length > 0) summary += $"  •  {(includesNew ? "Set up" : "Repaired")} {repaired} of {repairs.Length}  •  See Scan details";
            if (waitingForClose.Count>0) summary += $"  •  Waiting for {waitingForClose.Count} running game(s)";
            Message(summary);
        }
        catch (OperationCanceledException) { Message("Scan canceled. Showing previous results."); }
        catch (Exception ex) { Message($"Scan failed. {ex.Message}"); }
        finally
        {
            installing = false;
            scanning = null;
            Busy(false);
            Render();
        }
    }

    private static bool ContainsPath(string parent, string child) =>
        Path.GetFullPath(child).TrimEnd('\\').StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Path.TrimEndingDirectorySeparator(parent), Path.TrimEndingDirectorySeparator(child), StringComparison.OrdinalIgnoreCase);

    private void TilesResized(object sender, SizeChangedEventArgs e)
    {
        var tiles = (UniformGrid)sender;
        int columns = Math.Clamp((int)e.NewSize.Width / 392, 1, 4);
        if (tiles.Columns != columns) tiles.Columns = columns;
    }

    private void Render()
    {
        RenderVersions();
        var plans = result.Plans.Where(VersionVisible).ToList();
        int ready = plans.Count(p => p.IsNewInstall);
        int installed = plans.Count(p => p.CanLaunch);
        Summary.Text = $"{installed} playable   •   {ready} ready to install   •   {plans.Count - ready - installed} need setup";
        foreach (var button in new[] { All, Ready, Installed, Incompatible })
            button.Background = new SolidColorBrush((string)button.Tag == filter ? Color.FromRgb(54, 102, 65) : Color.FromRgb(47, 60, 67));
        All.Content = $"All ({plans.Count})";
        Ready.Content = $"Ready ({ready})";
        Installed.Content = $"Installed ({installed})";
        Incompatible.Content = $"Not compatible ({plans.Count(p => p.Incompatible)})";
        var query = ProfileSearch.Text.Trim();
        var rows = plans.Where(p => PrismInstances.Matches(p, query)).Where(p => filter switch
        {
            "Installed" => p.CanLaunch,
            "Incompatible" => p.Incompatible,
            "Ready" => p.IsNewInstall,
            _ => true
        }).Select(p => new Row(p.NeedsRepair && waitingForClose.Contains(p.Profile)
            ? p with { State = State.Blocked, Detail = "Close Minecraft to finish automatic repair." } : p, games.GetValueOrDefault(p.Profile.Folder))).ToArray();
        if (query.Length > 0) Summary.Text = $"{rows.Length} matching profiles  •  {plans.Count} total";
        Cards.ItemsSource = rows;
        Empty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = excludedGames.Count>0 && plans.Count==0 ? "No versions selected" : query.Length != 0 ? "No matching profiles" : plans.Count == 0 ? "No Minecraft profiles found" :
            filter == "Ready" ? "No new installs ready" :
            filter == "Incompatible" ? "All game and loader versions are supported" : "No playable MCo-op installations";
        EmptyText.Text = excludedGames.Count>0 && plans.Count==0 ? "Check a Minecraft version or clear the filters." : query.Length != 0 ? "Try a name, Minecraft version or loader, or clear the search." : plans.Count == 0 ? "Choose + New instance to start your library. Use Add folder to find an existing installation." :
            "Choose All to see your other profiles and setup requirements.";
        Report.Content = result.Notices.Count == 0 ? "Scan details" : $"Scan details ({result.Notices.Count})";
        SelfUpdate.Visibility = catalog.Installer != null ? Visibility.Visible : Visibility.Collapsed;
        SelfUpdate.Content = $"Update installer {catalog.Installer?.Version}";
        UpdateButtons();
    }

    private void FilterClick(object sender, RoutedEventArgs e)
    {
        filter = (string)((Button)sender).Tag;
        Render();
        Results.ScrollToHome();
    }

    private void FolderClick(object sender, RoutedEventArgs e)
    {
        var path = ((Row)((Button)sender).DataContext).Folder;
        try
        {
            if (!Directory.Exists(path)) throw new IOException("Game folder is missing. Scan again.");
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path } });
        }
        catch (Exception ex) { Message(ex.Message); }
    }

    private async void LaunchClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        await LaunchProfile((Row)button.DataContext, button);
    }

    private async Task LaunchProfile(Row row, Button? button, bool friends = false, JavaPlayer? player = null)
    {
        if (games.ContainsKey(row.Folder) || !row.Plan.CanLaunch || installing || scanning != null || launching) return;
        if (lastLaunch == row.Folder && Environment.TickCount64 - lastLaunchTime < 8000)
        {
            Message($"Launch already requested for {row.Name}. Check the launcher window.");
            return;
        }
        launching = true;
        if (button != null) button.Tag = "Checking…";
        Busy(true);
        bool refreshAfterLaunch = false;
        Message($"Checking {row.Name} before launch…");
        try
        {
            var roots = Roots;
            var current = await Task.Run(() => Scanner.Scan(roots, only: row.Plan.Profile, catalog: catalog).Plans.SingleOrDefault());
            refreshAfterLaunch = current?.CanLaunch != true || current.Removable != row.Plan.Removable;
            if (!IsLoaded) return;
            if (current?.CanAutoRepair == true)
            {
                if (button != null) button.Tag = "Repairing…";
                Message($"Repairing {row.Name} before launch…");
                installing = true;
                var outcome = (await Task.Run(() => InstallBatch.RunAsync([current], roots, catalog, github))).Single();
                installing = false;
                if (outcome.Error != null) throw new IOException(outcome.Error);
                if (outcome.Backup != null) lastReport = $"Repaired {row.Name}\nBackup: {outcome.Backup}\n\n";
                current = outcome.After;
            }
            if (current?.CanLaunch != true) throw new IOException(current?.Detail ?? "Profile changed. Rescan before launching.");
            var profile = current.Profile;
            if (!IsLoaded) return;
            LaunchRequest? request;
            if (IntegratedPrism.Default.Owns(profile))
            {
                Message("Verifying the included play runtime…");
                request = await Task.Run(() => IntegratedPrism.Default.Play(profile));
                await Task.Run(() => ClientLauncher.Recheck(current, roots, catalog));
                if (!IsLoaded) return;
            }
            else request = ClientLauncher.Resolve(profile);
            if (request == null)
            {
                var picker = new OpenFileDialog
                {
                    Title = $"Locate {profile.Launcher} to play {row.Name}",
                    Filter = "Windows launcher (*.exe)|*.exe", CheckFileExists = true
                };
                if (picker.ShowDialog(this) != true) { Message("Launch canceled."); return; }
                request = ClientLauncher.Resolve(profile, picker.FileName)!;
                // Files may have changed while the launcher picker was open.
                await Task.Run(() => ClientLauncher.Recheck(current, roots, catalog));
                if (!IsLoaded) return;
            }
            Installer.RequireClosed(profile);
            bool borderlessWindow=false, managedDisplay=false;
            if (!current.SharedFolder && current.State != State.Blocked)
            {
                Message("Checking shared Tweaks…");
                await Task.Run(() => Tweaks.Default.Apply(profile,out _,out borderlessWindow,out managedDisplay));
                if (!IsLoaded) return;
                Installer.RequireClosed(profile);
            }
            await Task.Run(()=>ClientLauncher.ConfigureGraphics(profile,request,managedDisplay));
            if(!IsLoaded) return;
            Installer.RequireClosed(profile);
            var monitor = new LaunchWatch(profile);
            if (button != null) button.Tag = "Launching…";
            Message($"Launching {row.Name} through {request.Launcher}…");
            long requested = DateTime.UtcNow.ToFileTimeUtc();
            if (friends && (current.State != State.Installed || current.SharedFolder))
                throw new IOException("Update this instance before opening Java Friends.");
            string? hint = friends ? FriendSettings.StageLaunch(profile, player) : null;
            Process started;
            try { started = Process.Start(request.Command) ?? throw new IOException($"Could not start {request.Launcher}."); }
            catch
            {
                if (hint != null) File.Delete(hint);
                throw;
            }
            using var process = started;
            if (IntegratedPrism.Default.Owns(profile)) HostRuntime(process, "Play  •  " + row.Name);
            lastLaunch = row.Folder;
            lastLaunchTime = Environment.TickCount64;
            var run = new Run(profile, request.Direct) { Borderless=borderlessWindow };
            games.Add(row.Folder, run);
            Message(run.Detail);
            _ = ObserveGame(run, monitor, requested);
        }
        catch (Exception ex)
        {
            refreshAfterLaunch = true;
            Message($"Could not launch {row.Name}. {ex.Message}");
            if (IsLoaded) MessageBox.Show(this, ex.Message, "Could not launch Minecraft", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            installing = false;
            if (refreshAfterLaunch && IsLoaded)
            {
                try
                {
                    result = await Task.Run(() => Scanner.Scan(Roots, catalog: catalog));
                    foreach (var pending in InstallBatch.Repairs(IdleProfiles)) WaitForClose(pending);
                }
                catch (Exception ex) { result = new([], []); Message($"Rescan failed. {ex.Message}"); }
            }
            if (button != null) button.Tag = "Launch";
            Rescan.ToolTip = "Search launcher folders and any folders you added";
            launching = false;
            Busy(false);
            Render();
        }
    }

    private void OptionsClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var row = (Row)button.DataContext;
        if ((!row.Plan.HasMod && !row.BuiltIn) || row.Session != null || scanning != null || installing || launching) return;
        var menu = new ContextMenu
        {
            PlacementTarget = button, Placement = PlacementMode.Bottom,
            BorderBrush = Brushes.Black, BorderThickness = new Thickness(2),
            Background = new SolidColorBrush(Color.FromRgb(57, 56, 64)), Padding = new Thickness(2)
        };
        var style = (Style)FindResource("ProfileAction");
        if (row.BuiltIn)
        {
            var edit = new MenuItem { Header = "Edit instance…", Style = style, ToolTip = "Manage mods, versions, worlds and settings" };
            edit.Click += async (_, _) => await OpenIntegrated(row.Plan.Profile);
            menu.Items.Add(edit);
        }
        if (row.Managed || (Installer.SupportsBedrock(row.Plan.Profile) && row.Plan.State == State.Installed))
        {
            var bridge = new MenuItem { Header = row.Managed ? "Disable Bedrock LAN…" : "Enable Bedrock LAN…", Style = style };
            bridge.Click += async (_, _) => await ChangeBedrock(row, !row.Managed);
            menu.Items.Add(bridge);
        }
        if (row.Plan.State == State.Different && !row.Plan.NeedsRepair)
        {
            var replace = new MenuItem { Header = "Replace…", Style = style };
            replace.Click += async (_, _) => await InstallRow(row);
            menu.Items.Add(replace);
        }
        var remove = new MenuItem
        {
            Header = "Remove MCo-op…", Style = style, IsEnabled = row.Plan.Removable != null && !row.Managed,
            Foreground = new SolidColorBrush(Color.FromRgb(255, 174, 149)),
            ToolTip = row.Managed ? "Disable Bedrock LAN first." : row.Plan.Removable?.Path ?? "Removal needs a single verified MCo-op file in an unshared game folder."
        };
        ToolTipService.SetShowOnDisabled(remove, true);
        remove.Click += async (_, _) => await RemoveMod(row);
        if (row.Plan.HasMod) menu.Items.Add(remove);
        menu.IsOpen = true;
    }

    private async void InstallClick(object sender, RoutedEventArgs e) => await InstallRow((Row)((Button)sender).DataContext);

    private async Task InstallRow(Row row)
    {
        if (!row.Active || scanning != null || installing || launching) return;
        if (row.Plan.State == State.Different && !row.Plan.NeedsRepair && !ConfirmBackup(row, remove: false)) return;
        await Apply([row.Plan]);
    }

    private async Task RemoveMod(Row row)
    {
        if (row.Plan.Removable == null || installing || scanning != null || launching) return;
        if (!ConfirmBackup(row, remove: true)) return;
        installing = true;
        Busy(true);
        Message($"Backing up MCo-op for {row.Name}…");
        string? backup = null;
        try
        {
            var roots = Roots;
            backup = await Task.Run(() => Installer.Remove(row.Plan, roots, catalog));
            lastReport = $"Last removal\n{row.Name}\nOriginal: {row.Plan.Removable.Path}\nBackup: {backup}\n\n";
            Message($"Removed MCo-op from {row.Name}  •  See Scan details for the backup");
        }
        catch (Exception ex)
        {
            Message("Could not remove MCo-op. Close Minecraft and check this profile.");
            MessageBox.Show(this, ex.Message, "Removal failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        try
        {
            result = await Task.Run(() => Scanner.Scan(Roots, catalog: catalog));
            if (backup != null && result.Plans.SingleOrDefault(p => p.Profile == row.Plan.Profile)?.HasMod != false)
                Message("Backup saved. Check the profile in Scan details before playing.");
        }
        catch (Exception ex) { Message($"Rescan failed. Check Scan details. {ex.Message}"); }
        finally
        {
            installing = false;
            IncludeOther.IsChecked = false;
            Busy(false);
            Render();
        }
    }

    private async Task Apply(Plan[] plans)
    {
        if (installing || scanning != null || plans.Length == 0) return;
        installing = true;
        Busy(true);
        Message($"Preparing {plans.Length} installation(s)…");
        try
        {
            var roots = Roots;
            var progress = new Progress<string>(s => { if (installing) Message(s); });
            var outcomes = await Task.Run(() => InstallBatch.RunAsync(plans, roots, catalog, github, progress));
            lastReport = "Last installation\n" + string.Join("\n", outcomes.Select(o =>
                $"{o.Before.Profile.Name} — {o.Error ?? "Verified"}\n{o.Before.Profile.Mods}" +
                (o.Backup == null ? "" : $"\nBackup: {o.Backup}"))) + "\n\n";
            int succeeded = outcomes.Count(o => o.Error == null);
            result = await Task.Run(() => Scanner.Scan(roots, catalog: catalog));
            if (filter == "Ready" && succeeded > 0) filter = "Installed";
            Message($"Verified {succeeded} of {plans.Length}  •  {outcomes.Count(o => o.Backup != null)} backups  •  See Scan details");
            if (succeeded != plans.Length) ShowText("Some profiles need attention", lastReport);
        }
        catch (Exception ex)
        {
            Message("Could not verify the installation. Rescan to check your mods.");
            MessageBox.Show(this, ex.Message, "Installation check failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            installing = false;
            IncludeOther.IsChecked = false;
            Busy(false);
            Render();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (installing) { e.Cancel = true; Message("Finishing file verification before closing…"); }
        else
        {
            updateTimer.Stop();
            retryTimer.Stop();
            scanning?.Cancel();
            foreach (var run in games.Values.ToArray()) run.Cancel.Cancel();
        }
    }

    private Window Dialog(string title, UIElement body, int width, int height) => new()
    {
        Title = title, Owner = this, Width = width, Height = Math.Min(height, SystemParameters.WorkArea.Height - 30),
        MinWidth = 480, MinHeight = 240, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = Background, Foreground = Foreground, FontSize = 14, Icon = Icon, Content = body
    };

    private bool ConfirmBackup(Row row, bool remove)
    {
        var body = new DockPanel { Margin = new Thickness(18) };
        var dialog = Dialog(remove ? "Remove MCo-op?" : "Back up and replace MCo-op?", body, 650, 370);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var confirm = new Button { Content = remove ? "Back up and remove" : "Back up and replace",
            Background = remove ? Brushes.Maroon : Brushes.SaddleBrown };
        controls.Children.Add(cancel);
        controls.Children.Add(confirm);
        DockPanel.SetDock(controls, Dock.Bottom);
        body.Children.Add(controls);
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = row.Name, Style = (Style)FindResource("Title"), TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock
        {
            Text = remove ? "Close Minecraft first. Move this file out of mods and into “MCo-op backups” in this game folder?"
                          : "Move the current jar to “MCo-op backups” in this game folder? It may be a custom build.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6)
        });
        text.Children.Add(new TextBlock { Text = row.Plan.Removable?.Path, Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock
        {
            Text = remove ? "Worlds, settings, Fabric API and other mods will stay in place. You can reinstall MCo-op later."
                          : "Then install and verify the following files in mods",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 5)
        });
        if (!remove)
        {
            foreach (var file in row.Plan.Files)
                text.Children.Add(new TextBlock { Text = file.Name, FontFamily = new FontFamily("Consolas"), Foreground = Brushes.LightGreen });
        }
        body.Children.Add(new ScrollViewer { Content = text, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        confirm.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => cancel.Focus();
        return dialog.ShowDialog() == true;
    }

    private async void AddClick(object sender, RoutedEventArgs e)
    {
        var body = new StackPanel { Margin = new Thickness(18) };
        var dialog = Dialog("Add a Minecraft folder", body, 640, 273);
        body.Children.Add(new TextBlock { Text = "Choose a launcher, instance, or parent folder", Style = (Style)FindResource("Title"), FontSize = 18, TextWrapping = TextWrapping.Wrap });
        var input = new TextBox { Padding = new Thickness(7), Margin = new Thickness(0, 12, 0, 8), FontSize = 15 };
        System.Windows.Automation.AutomationProperties.SetName(input, "Folder path");
        body.Children.Add(input);
        var hint = new TextBlock { Text = "Paste a path or scan local drives for vanilla and modded profiles. Added folders stay in this session only.", TextWrapping = TextWrapping.Wrap, MinHeight = 52 };
        body.Children.Add(hint);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var browse = new Button { Content = "Browse…", Margin = new Thickness(0, 0, 8, 0) };
        var drives = new Button { Content = "Scan drives", Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Search fixed local drives for Minecraft launcher files. Cancel at any time." };
        controls.Children.Add(drives);
        var submit = new Button { Content = "Scan folder", IsDefault = true, Background = Brushes.DarkOliveGreen };
        controls.Children.Add(browse);
        controls.Children.Add(submit);
        body.Children.Add(controls);
        string? folder = null;
        drives.Click += (_, _) => dialog.DialogResult = true;
        browse.Click += (_, _) =>
        {
            var picker = new OpenFolderDialog { Title = "Choose a folder to search" };
            if (picker.ShowDialog(dialog) == true) input.Text = picker.FolderName;
        };
        submit.Click += (_, _) =>
        {
            var path = Environment.ExpandEnvironmentVariables(input.Text.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
            {
                hint.Text = "Enter the full path to an existing folder.";
                hint.Foreground = Brushes.Gold;
                return;
            }
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            dialog.DialogResult = true;
        };
        dialog.Loaded += (_, _) => input.Focus();
        if (dialog.ShowDialog() != true) return;
        if (folder != null) added.Add(folder);
        filter = "All";
        await Refresh(manual: folder, searchDrives: folder == null);
    }

    private void ShowText(string title, string text)
    {
        var body = new TextBox
        {
            Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"),
            Background = new SolidColorBrush(Color.FromRgb(39,38,45)), Foreground = Brushes.AntiqueWhite,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(15), Padding = new Thickness(14)
        };
        Dialog(title, body, 715, 490).ShowDialog();
    }

    private void ReportClick(object sender, RoutedEventArgs e)
    {
        ShowText("Scan details", lastReport + "Launcher folders found\n" + string.Join("\n", Roots.Where(Directory.Exists)) +
            "\n\nThe search skips saves, linked directories and large content folders. It searches up to seven levels deep. Add a more specific folder if needed.\n\n" +
            (result.Notices.Count > 0 ? "Scan notices\n" + string.Join("\n", result.Notices) : "No scan errors.") +
            "\n\n" + string.Join("\n\n", result.Plans.Select(p => $"{p.Profile.Name}  /  {p.Profile.Game}  /  {p.Profile.Loader}\n{p.Profile.Mods}\n{p.Detail}")));
    }

    private void InfoClick(object sender, RoutedEventArgs e)
    {
        using var license = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("LICENSE")!);
        var matrix = string.Join("\n", catalog.Mods.Select(r =>
            $"{r.Game,-8} Java {r.Java,-2}   " + string.Join(" or ", r.Loaders.Select(kv => $"{kv.Key} {kv.Value}{(kv.Key == "Cleanroom" ? "" : "+")}")) + $"   •   Mod {r.Version}"));
        using var prism = new StreamReader(typeof(IntegratedPrism).Assembly.GetManifestResourceStream("Prism.COPYING")!);
        using var gpl = new StreamReader(typeof(IntegratedPrism).Assembly.GetManifestResourceStream("Prism.LICENSE")!);
        ShowText("Supported versions and credits", "MCo-op  /  Java Edition  /  Includes pre-releases\n\n" + matrix +
            "\n\nChoose New instance to create a managed profile. The included Prism Launcher 12.0.0 handles accounts, Java and downloads. The separate MCo-op Editor is an unofficial Prism fork. Fabric API is included when missing. MCo-op includes e4mc. Remove standalone e4mc first.\n\n" +
            "For Java 26.3, install MCo-op and use the profile menu to enable the Bedrock LAN preview. It includes Geyser, Floodgate and BedrockLAN. See the Bedrock tools release ZIP for licenses and helper source.\n\n" +
            "Use separate game folders for different modded versions. Forge 1.12.2 bundles Mixin and may conflict with other Mixin providers. Back up important worlds. The mod can download native libraries on first use.\n\n" +
            "https://github.com/jyoung2000/mCo-op/releases\nFabric API • Apache 2.0 • license inside each API jar\n\n" + license.ReadToEnd() +
            "\n\nPrism Launcher 12.0.0 • GPL-3.0-only\nhttps://github.com/PrismLauncher/PrismLauncher/tree/12.0.0\n" +
            "Editor changes and pinned source • installer/Companion in the accompanying sources\n" + prism.ReadToEnd() + "\n" + gpl.ReadToEnd());
    }
}
