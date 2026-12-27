using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MCoop;

public partial class MainWindow
{
    private void FriendsClick(object sender, RoutedEventArgs e)
    {
        if (scanning != null || installing || launching) return;
        if (TweakMenu.Content != null) CloseTweaks();
        if (FriendsMenu.Content != null) { CloseFriends(); return; }
        var plans = result.Plans.Where(p => p.Profile.Game == "26.3" && p.State == State.Installed && p.CanLaunch
            && !p.SharedFolder)
            .OrderByDescending(p => games.ContainsKey(p.Profile.Folder) || Installer.InUse(p.Profile))
            .ThenByDescending(p => IntegratedPrism.Default.Owns(p.Profile)).ToArray();
        LibrarySidebar.Visibility = LibraryBody.Visibility = Visibility.Collapsed;
        FriendsMenu.Content = new JavaFriends(plans, DirectorySettings, CloseFriends, LaunchFriends,
            body => Dialog("MCo-op  •  Add friend", body, 548, 392)) {
                RunGuest = LaunchGuest,
                PackInstalled = async folder => { added.Add(folder); await Refresh(); }
            };
        FriendsMenu.Visibility = Visibility.Visible;
    }

    private void CloseFriends()
    {
        FriendsMenu.Visibility = FriendOptions.Visibility = Visibility.Collapsed;
        FriendsMenu.Content = FriendOptions.Content = null;
        LibrarySidebar.Visibility = LibraryBody.Visibility = Visibility.Visible;
    }

    private async void LaunchFriends(JavaFriends picker, JavaPlayer? player)
    {
        if (installing || launching || scanning != null) return;
        CloseFriends();
        var plan = picker.Selected;
        if (plan == null)
        {
            installing = true;
            Busy(true);
            try
            {
                var root = IntegratedPrism.Default.Library;
                string name = "Java Friends";
                for (int i=2; Directory.Exists(Path.Combine(root, "instances", name)); i++) name = $"Java Friends {i}";
                var created = await Task.Run(() => PrismInstances.Create(root, name, PrismInstances.Clean));
                added.Add(created);
                installing = false;
                await Refresh();
                plan = result.Plans.Single(p => ContainsPath(created, p.Profile.Folder));
            }
            catch (Exception ex) { Message("Could not prepare Java Friends. " + ex.Message); return; }
            finally { installing = false; Busy(false); }
        }
        if (IsLoaded) await LaunchProfile(new Row(plan, null), null, true, player);
    }

    private void DirectorySettings()
    {
        if (scanning != null || installing || launching) return;
        var profiles = result.Plans.Where(p => p.Profile.Game == "26.3" && p.State == State.Installed &&
            !p.SharedFolder && !games.ContainsKey(p.Profile.Folder)).Select(p => p.Profile).ToArray();
        var body = new StackPanel { Margin = new Thickness(22) };
        FriendsMenu.Visibility = Visibility.Collapsed;
        FriendOptions.Content = new ScrollViewer {
            Content = body, Background = new SolidColorBrush(Color.FromRgb(28,38,44)),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        FriendOptions.Visibility = Visibility.Visible;
        body.MaxWidth = 760;
        var scene = new Image { Source = PixelArt.Panorama("Friends"), Height = 68, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(scene, BitmapScalingMode.NearestNeighbor);
        body.Children.Add(scene);
        TextBlock Line(string text)
        {
            var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,9,0,5) };
            body.Children.Add(line);
            return line;
        }
        Line("Advanced • Private directory").Style = (Style)FindResource("Title");
        Line("Use the same trusted server as your friends. Its operator can see your profile, friendships, activity and guest address.").Foreground = Brushes.Wheat;
        var select = new ComboBox { Height = 32, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(select, "Friends instance");
        foreach (var p in profiles) select.Items.Add(new ComboBoxItem {
            Content = $"{p.Name}  •  {p.Loader}  •  {p.Launcher}", ToolTip = p.Folder });
        body.Children.Add(select);
        Line("Friends server URL");
        var url = new TextBox { Height = 36, Padding = new Thickness(8,3,8,3), VerticalContentAlignment = VerticalAlignment.Center,
            Background = Brushes.Black, Foreground = Brushes.Ivory, CaretBrush = Brushes.White, MaxLength = 512 };
        AutomationProperties.SetName(url, "Friends server URL");
        body.Children.Add(url);
        var feedback = Line("Install or update MCo-op on a 26.3 instance and close the game to set up Friends.");
        feedback.MinHeight = 44;
        AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
        var buttons = new DockPanel();
        body.Children.Add(buttons);
        Button Action(string text, int color)
        {
            var button = new Button { Content = text, Margin = new Thickness(0,4,6,0), Padding = new Thickness(10,3,10,3),
                Background = new SolidColorBrush(Color.FromRgb((byte)(color>>16), (byte)(color>>8), (byte)color)) };
            buttons.Children.Add(button);
            return button;
        }
        var guide = Action("Setup guide", 0x345874);
        var off = Action("Turn off", 0x535961);
        var save = Action("Save server", 0x397130);
        var done = Action("Back", 0x535961);
        done.Click += (_,_) => {
            FriendOptions.Visibility = Visibility.Collapsed;
            FriendOptions.Content = null;
            FriendsMenu.Visibility = Visibility.Visible;
        };
        void Change(bool write, bool disable = false)
        {
            if (select.SelectedIndex < 0) return;
            try
            {
                var p = profiles[select.SelectedIndex];
                string value = write ? FriendSettings.Save(p, disable ? null : url.Text) : FriendSettings.Read(p);
                url.Text = value;
                save.IsEnabled = url.IsEnabled = true;
                off.IsEnabled = value.Length != 0;
                feedback.Foreground = Brushes.PaleGreen;
                feedback.Text = value.Length == 0 ? "Minecraft Java Friends is active. No server URL required." :
                    (write ? "Saved. " : "") + "In game, open Co-op Worlds → Friends or type /coop friends.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                if (!write) { url.Clear(); url.IsEnabled = off.IsEnabled = save.IsEnabled = false; }
                feedback.Foreground = Brushes.LightSalmon;
                feedback.Text = ex.Message;
            }
        }
        select.SelectionChanged += (_, _) => Change(false);
        save.Click += (_, _) => Change(true);
        off.Click += (_, _) => Change(true, true);
        guide.Click += (_, _) => {
            const string link = "https://github.com/jyoung2000/mCo-op/blob/v0.1.7/friends/README.md";
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { feedback.Text = link; }
        };
        if (profiles.Length > 0) select.SelectedIndex = 0;
        else select.IsEnabled = url.IsEnabled = off.IsEnabled = save.IsEnabled = false;

    }
}
