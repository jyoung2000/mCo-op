using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;

namespace MCoop;

public partial class JavaFriends : UserControl
{
    private readonly JavaPlayers players = new();
    private readonly Action advanced;
    private CancellationTokenSource? lookup;
    internal JavaPlayer? Player { get; private set; }
    internal Plan? Selected => (Instances.SelectedItem as ComboBoxItem)?.Tag as Plan;

    internal JavaFriends(Plan[] profiles, Action advanced)
    {
        this.advanced = advanced;
        InitializeComponent();
        Scene.Source = PixelArt.Panorama("Java Friends");
        Block.Source = PixelArt.Block("26.3");
        foreach (var plan in profiles)
        {
            var p = plan.Profile;
            Instances.Items.Add(new ComboBoxItem { Content = $"{p.Name} • {p.Loader}", ToolTip = p.Folder, Tag = plan });
        }
        if (profiles.Length == 0)
            Instances.Items.Add(new ComboBoxItem { Content = "Create a new Friends instance" });
        Instances.SelectedIndex = 0;
        Note.Text = profiles.Length == 0
            ? "Create & play adds a separate NeoForge instance with MCo-op. Sign in to Minecraft to send or accept invitations."
            : "Already playing? Open Friends with /coop friends.";
        Reset();
        Loaded += (_,_) => Query.Focus();
        Unloaded += (_,_) => lookup?.Cancel();
    }

    private void Reset()
    {
        lookup?.Cancel();
        lookup = null;
        Player = null;
        PlayerName.Text = "Your invites";
        Feedback.Text = "Open incoming requests in Minecraft, or search for a player above.";
        Skin.Source = null;
        Block.Visibility = Visibility.Visible;
        Open.Content = Selected == null ? "Create & play" : "Open Friends in game";
        Open.IsEnabled = string.IsNullOrWhiteSpace(Query.Text);
        Lookup.IsEnabled = !Open.IsEnabled;
    }

    private void QueryChanged(object sender, TextChangedEventArgs e)
    {
        if (Open != null) Reset();
    }

    private void QueryKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !Lookup.IsEnabled) return;
        e.Handled = true;
        SearchClick(sender, e);
    }

    private async void SearchClick(object sender, RoutedEventArgs e)
    {
        Reset();
        Lookup.IsEnabled = false;
        using var current = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        lookup = current;
        PlayerName.Text = "Finding player…";
        Feedback.Text = "Looking up the Java profile.";
        try
        {
            var player = await players.Search(Query.Text, current.Token);
            current.Token.ThrowIfCancellationRequested();
            Player = player;
            PlayerName.Text = player.Name;
            Open.Content = Selected == null ? "Create & play" : "Review invite in game";
            Open.IsEnabled = true;
            Feedback.Text = "Loading skin…";
            var skin = await players.Skin(player.Id, current.Token);
            current.Token.ThrowIfCancellationRequested();
            if (skin != null)
            {
                Skin.Source = PlayerPreview.Front(skin);
                Block.Visibility = Visibility.Collapsed;
                AutomationProperties.SetName(Skin, player.Name + " skin");
            }
            Feedback.Text = (skin == null ? "Default skin. " : "") + "Confirm the invitation in Minecraft. Nothing has been sent.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (lookup != current) return;
            if (Player == null) PlayerName.Text = "Player search";
            Feedback.Text = Player != null ? "Skin unavailable. You can still review this player in game."
                : ex is IOException ? ex.Message : "Could not reach Minecraft. Check your connection and retry.";
        }
        finally
        {
            if (lookup == current) { lookup = null; Lookup.IsEnabled = Query.Text.Trim().Length > 0; }
        }
    }

    private void AdvancedClick(object sender, RoutedEventArgs e) => advanced();

    private void InboxClick(object sender, RoutedEventArgs e)
    {
        Query.Clear();
        if (Selected == null) { Feedback.Text = "Choose Create & play to open your invitations."; return; }
        OpenClick(sender, e);
    }

    private void OpenClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Selected != null && FriendSettings.Read(Selected.Profile).Length > 0)
            {
                Feedback.Text = "This instance uses a private directory. Choose Advanced → Turn off to switch to Minecraft Friends.";
                return;
            }
            Window.GetWindow(this).DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Feedback.Text = ex.Message; }
    }
}
