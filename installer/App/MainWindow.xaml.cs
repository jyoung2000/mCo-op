using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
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
    private string[] Roots => (arguments is ["--folder", var root] ? new[] { root } : Scanner.Defaults()).Concat(added).ToArray();

    private sealed record Row(Plan Plan)
    {
        private Profile Profile => Plan.Profile;
        public ImageSource Icon { get; } = PixelArt.Block(Plan.Profile.Game);
        public string Name => Profile.Name;
        public string Version => $"MC {Profile.Game}";
        public string Requirements => $"{Profile.Launcher}   •   {Profile.Loader} {Profile.Version}" +
            (Release.For(Profile) is {} r ? $"   •   Java {r.Java}" : "");
        public string Folder => Profile.Folder;
        public string Detail => Plan.Detail;
        public string Action => Plan.Action;
        public Visibility LaunchVisibility => Plan.CanLaunch ? Visibility.Visible : Visibility.Collapsed;
        public Visibility FileVisibility => Plan.CanLaunch && !Plan.CanInstall ? Visibility.Collapsed : Visibility.Visible;
        public string FileLabel => Plan.CanLaunch && Plan.State == State.Different ? "•••" : Action;
        public int FileWidth => !Plan.CanLaunch ? 130 : Plan.CanUpdate ? 80 : 42;
        public string LaunchName => $"Launch · {Name}";
        public string LaunchHint => $"Play {Name} with {Profile.Launcher}\n{Folder}";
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
            State.Different when Plan.CanLaunch => "#60636B",
            State.Different => "#865933",
            State.Installed => "#286453",
            _ => "#52545E"
        };
        public override string ToString() => $"{Name}, Minecraft {Version}, {Detail}";
    }

    public MainWindow()
    {
        InitializeComponent();
        Title = $"MCo-op Installer {GitHubUpdates.Current}";
        VersionBadge.Text = $"INSTALLER {GitHubUpdates.Current}  •  JAVA EDITION";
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
        CheckUpdates.IsEnabled = SelfUpdate.IsEnabled = Cards.IsEnabled = Add.IsEnabled = Report.IsEnabled = !busy;
        InstallAll.IsEnabled = UpdateAll.IsEnabled = IncludeOther.IsEnabled = false;
        Rescan.IsEnabled = !installing && !launching;
        Rescan.Content = scanning != null ? "Cancel" : "Rescan";
    }

    private void Message(string text)
    {
        Status.Text = text;
        Status.ToolTip = text;
    }

    private async Task Refresh(bool check = false, string? manual = null)
    {
        using var cts = new CancellationTokenSource();
        scanning = cts;
        Busy(true);
        IncludeOther.IsChecked = false;
        Summary.Text = "Searching launcher folders…";
        Message("Checking profiles and mod files…");
        var roots = Roots;
        var progress = new Progress<string>(s => { if (scanning == cts) Message(s); });
        try
        {
            if (check) await CheckGitHub(cts.Token);
            result = await Task.Run(() => Scanner.Scan(roots, cts.Token, progress, catalog: catalog));
            string summary = $"{result.Plans.Count} profiles checked";
            if (result.Notices.Count != 0) summary += $"  •  {result.Notices.Count} scan notices";
            if (manual != null)
            {
                bool here = result.Plans.Any(p => ContainsPath(manual, p.Profile.Folder) || ContainsPath(p.Profile.Folder, manual));
                summary = here ? $"Added {manual}" : $"No profile matched {manual}. Check Scan details.";
            }
            Message(summary);
        }
        catch (OperationCanceledException) { Message("Scan canceled. Showing previous results."); }
        catch (Exception ex) { Message($"Scan failed. {ex.Message}"); }
        finally
        {
            scanning = null;
            Busy(false);
            Render();
        }
    }

    private static bool ContainsPath(string parent, string child) =>
        Path.GetFullPath(child).TrimEnd('\\').StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Path.TrimEndingDirectorySeparator(parent), Path.TrimEndingDirectorySeparator(child), StringComparison.OrdinalIgnoreCase);

    private void Render()
    {
        var plans = result.Plans;
        int ready = plans.Count(p => p.IsNewInstall);
        int installed = plans.Count(p => p.HasMod);
        Summary.Text = $"{ready} ready   •   {installed} installed   •   {plans.Count - ready - installed} need setup";
        foreach (var button in new[] { All, Ready, Installed, Incompatible })
            button.Background = new SolidColorBrush((string)button.Tag == filter ? Color.FromRgb(64, 105, 64) : Color.FromRgb(76, 77, 86));
        All.Content = $"All ({plans.Count})";
        Ready.Content = $"Ready ({ready})";
        Installed.Content = $"Installed ({installed})";
        Incompatible.Content = $"Not compatible ({plans.Count(p => p.Incompatible)})";
        var rows = plans.Where(p => filter switch
        {
            "Installed" => p.HasMod,
            "Incompatible" => p.Incompatible,
            "Ready" => p.IsNewInstall,
            _ => true
        }).Select(p => new Row(p)).ToArray();
        Cards.ItemsSource = rows;
        Empty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = plans.Count == 0 ? "No Minecraft profiles found" :
            filter == "Ready" ? "No new installs ready" :
            filter == "Incompatible" ? "All game and loader versions are supported" : "No MCo-op jars found";
        EmptyText.Text = plans.Count == 0 ? "Launch a supported Minecraft instance once, then use Add folder to select your launcher or instance directory." :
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
        var row = (Row)((Button)sender).DataContext;
        if (!row.Plan.CanLaunch || installing || scanning != null || launching) return;
        if (lastLaunch == row.Folder && Environment.TickCount64 - lastLaunchTime < 8000)
        {
            Message($"Launch already requested for {row.Name}. Check the launcher window.");
            return;
        }
        launching = true;
        Busy(true);
        Message($"Checking {row.Name} before launch…");
        try
        {
            var roots = Roots;
            var profile = await Task.Run(() => ClientLauncher.Recheck(row.Plan, roots, catalog));
            if (!IsLoaded) return;
            var request = ClientLauncher.Resolve(profile);
            if (request == null)
            {
                var picker = new OpenFileDialog
                {
                    Title = $"Locate {profile.Launcher} to play {row.Name}",
                    Filter = "Windows launcher (*.exe)|*.exe", CheckFileExists = true
                };
                if (picker.ShowDialog(this) != true) { Message("Launch canceled."); return; }
                request = ClientLauncher.Resolve(profile, picker.FileName)!;
            }
            using var process = Process.Start(request.Command) ?? throw new IOException($"Could not start {request.Launcher}.");
            lastLaunch = row.Folder;
            lastLaunchTime = Environment.TickCount64;
            Message(request.Direct ? $"Requested {row.Name} in {request.Launcher}. Check the launcher for any prompts." :
                $"Select {row.Name} in {request.Launcher} and click Play.");
        }
        catch (Exception ex)
        {
            Message($"Could not launch {row.Name}. {ex.Message}");
            if (IsLoaded) MessageBox.Show(this, ex.Message, "Could not launch Minecraft", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            launching = false;
            Busy(false);
            UpdateButtons();
        }
    }

    private async void InstallClick(object sender, RoutedEventArgs e)
    {
        var row = (Row)((Button)sender).DataContext;
        if (!row.Active || scanning != null || installing || launching) return;
        if (row.Plan.State == State.Different && !ConfirmReplacement(row)) return;
        await Apply([row.Plan]);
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
        else { updateTimer.Stop(); scanning?.Cancel(); }
    }

    private Window Dialog(string title, UIElement body, int width, int height) => new()
    {
        Title = title, Owner = this, Width = width, Height = Math.Min(height, SystemParameters.WorkArea.Height - 30),
        MinWidth = 480, MinHeight = 240, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = Background, Foreground = Foreground, FontSize = 14, Icon = Icon, Content = body
    };

    private bool ConfirmReplacement(Row row)
    {
        var body = new DockPanel { Margin = new Thickness(18) };
        var dialog = Dialog("Back up and replace MCo-op?", body, 650, 370);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var confirm = new Button { Content = "Back up and replace", Background = Brushes.SaddleBrown };
        controls.Children.Add(cancel);
        controls.Children.Add(confirm);
        DockPanel.SetDock(controls, Dock.Bottom);
        body.Children.Add(controls);
        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = row.Name, Style = (Style)FindResource("Title"), TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock
        {
            Text = "Move the current jar to “MCo-op backups” in this game folder? It may be a custom build.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 6)
        });
        text.Children.Add(new TextBlock { Text = row.Plan.Previous, Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock
        {
            Text = "Then install and verify the following files in mods", Margin = new Thickness(0, 12, 0, 5)
        });
        foreach (var file in row.Plan.Files)
            text.Children.Add(new TextBlock { Text = file.Name, FontFamily = new FontFamily("Consolas"), Foreground = Brushes.LightGreen });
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
        var hint = new TextBlock { Text = "Paste a path or browse. Added folders stay in this session only.", TextWrapping = TextWrapping.Wrap, MinHeight = 46 };
        body.Children.Add(hint);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var browse = new Button { Content = "Browse…", Margin = new Thickness(0, 0, 8, 0) };
        var submit = new Button { Content = "Scan folder", IsDefault = true, Background = Brushes.DarkOliveGreen };
        controls.Children.Add(browse);
        controls.Children.Add(submit);
        body.Children.Add(controls);
        string? folder = null;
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
        if (dialog.ShowDialog() != true || folder == null) return;
        added.Add(folder);
        filter = "All";
        await Refresh(manual: folder);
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
        ShowText("Supported versions and credits", "MCo-op  /  Java Edition  /  Includes pre-releases\n\n" + matrix +
            "\n\nSet up a loader and the listed Java runtime in your launcher. Java versions are requirements, not checks of your launcher settings. Fabric API is included when missing. MCo-op includes e4mc. Remove standalone e4mc first.\n\n" +
            "Use separate game folders for different modded versions. Forge 1.12.2 bundles Mixin and may conflict with other Mixin providers. Back up important worlds. The mod can download native libraries on first use.\n\n" +
            "https://github.com/jyoung2000/mCo-op/releases\nFabric API • Apache 2.0 • license inside each API jar\n\n" + license.ReadToEnd());
    }
}
