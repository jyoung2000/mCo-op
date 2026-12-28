using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;

namespace MCoop;

public partial class JavaFriends : UserControl
{
    private readonly JavaPlayers players = new();
    internal Action<Profile,FriendEntry,Activity,Guid>? RunGuest;
    private string notice = "";
    private long expires;
    private void ShowStatus(string message)
    {
        notice = message;
        expires = Environment.TickCount64 + 14000;
        Status.Text = message;
    }
    private readonly Action advanced;
    private CancellationTokenSource? lookup;
    internal JavaPlayer? Player { get; private set; }
    internal Plan? Selected => (Instances.SelectedItem as ComboBoxItem)?.Tag as Plan;

    private readonly Action back;
    private readonly Action<JavaFriends,JavaPlayer?> launch;
    private readonly Func<UIElement,Window> dialog;
    private Window? popup;

    internal JavaFriends(Plan[] profiles, Action advanced, Action back,
        Action<JavaFriends,JavaPlayer?> launch, Func<UIElement,Window> dialog)
    {
        this.advanced = advanced;
        this.back = back;
        this.launch = launch;
        this.dialog = dialog;
        InitializeComponent();
        Page.Children.Remove(SearchPanel);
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
        Reset();
        Instances.SelectionChanged += async (_,_) => {
            expires = 0;
            session = null;
            list = null;
            Reset();
            await RefreshList();
        };
        Loaded += async (_,_) => {
            Instances.Focus();
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
            try {
                do { await RefreshList(); } while (await timer.WaitForNextTickAsync(lifetime.Token));
            } catch (OperationCanceledException) { }
        };
        Unloaded += (_,_) => { lookup?.Cancel(); lifetime.Cancel(); };
    }

    private readonly CancellationTokenSource lifetime = new();
    private LocalFriends? session;
    private FriendList? list;
    private bool sending;
    private int generation;
    private bool Connected => session != null && list?.Ready == true;

    private async Task RefreshList()
    {
        if (sending || lifetime.IsCancellationRequested) return;
        int version = ++generation;
        var selected = Selected;
        LocalFriends? local = null;
        FriendList? snapshot = null;
        try
        {
            if (selected != null) local = LocalFriends.Find(selected.Profile);
            if (local != null) snapshot = await local.List(lifetime.Token);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { local = null; }
        if (version != generation || lifetime.IsCancellationRequested) return;
        bool changed = list?.Account != snapshot?.Account || list?.Ready != snapshot?.Ready;
        bool redraw = changed || list == null || snapshot == null || list.Message != snapshot.Message
            || !list.Rows.SequenceEqual(snapshot.Rows)
            || !(list.Activity ?? []).SequenceEqual(snapshot.Activity ?? [])
            || (expires != 0 && Environment.TickCount64 >= expires);
        session = local;
        list = snapshot;
        if (!redraw) return;
        if (changed || Environment.TickCount64 >= expires) expires = 0;
        if (changed && lookup == null)
            Feedback.Text = Player == null ? Prompt() : Connected ? "Check the name and skin." : "Start Minecraft to invite.";
        Draw();
    }

    private string Prompt() => Connected ? "Search by exact Java name." : "Start Minecraft to send or accept invites.";

    private void Draw()
    {
        Account.Text = list == null ? "Minecraft Java 26.3" : list.User;
        PopupAccount.Text = list?.User ?? "";
        Play.Content = Connected ? "Refresh" : Selected == null ? "Create & play" : "Open in Minecraft";
        Play.IsEnabled = !sending && list is not { Ready: false };
        Open.Content = Connected ? "Send invite" : Play.Content;
        Open.IsEnabled = Play.IsEnabled && Player != null && lookup == null;
        Inbox.Children.Clear();
        if (!Connected)
        {
            Note.Text = "Search for a Java player with + Add friend.";
            Status.Text = list?.Message ?? (Selected == null ? "Creates a new 26.3 instance with MCo-op."
                : "Keep your signed-in game open to use Friends here.");
            return;
        }
        int total = list!.Rows.Count(r => r.Relation == "friend");
        int online = list.Rows.Count(r => r.Relation == "friend" && r.State == "online");
        Status.Text = $"{online} online   •   {total} {(total == 1 ? "friend" : "friends")}";
        if (Environment.TickCount64 < expires) Status.Text = notice;
        var requests = list.Rows.Where(r => r.Relation == "incoming").ToArray();
        Note.Text = requests.Length == 0 ? "Your friends" : $"Friend requests ({requests.Length})";
        foreach (var row in requests)
        {
            var line = new DockPanel { Margin = new Thickness(0,4,0,4), LastChildFill = true };
            var accept = new Button { Content = "Accept", Width = 198, MinHeight = 40, IsEnabled = !sending,
                Margin = new Thickness(8,0,48,0),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(57,116,49)) };
            AutomationProperties.SetName(accept, "Accept " + row.Name);
            accept.Click += async (_,_) => await Perform(row);
            DockPanel.SetDock(accept, Dock.Right);
            line.Children.Add(accept);
            line.Children.Add(PixelArt.MenuIcon("person",40));
            line.Children.Add(new TextBlock { Text = row.Name, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4,0,0,0), FontWeight = FontWeights.SemiBold, FontSize = 16,
                Foreground = System.Windows.Media.Brushes.White });
            Inbox.Children.Add(new Border { Child = line, Padding = new Thickness(16,4,12,4),
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(39,57,66)) });
        }
        if (requests.Length > 0 && total > 0)
            Inbox.Children.Add(new TextBlock { Text = "Your friends", FontSize = 16, FontWeight = FontWeights.SemiBold,
                Foreground = Note.Foreground, Margin = new Thickness(0,16,0,6) });
        if (total == 0 && requests.Length == 0)
            Inbox.Children.Add(new TextBlock { Text = "Use + Add friend to find a player by Java username.",
                Foreground = Note.Foreground, Margin = new Thickness(0,8,0,0) });
        var friends = list.Rows.Where(r => r.Relation == "friend")
            .Select(r => (Row: r, Activity: list.Activity?.FirstOrDefault(a => a.Id == r.Id)));
        foreach (var friend in friends.OrderByDescending(f => f.Activity?.Asks == true)
            .ThenByDescending(f => f.Activity?.State == "coop")
            .ThenByDescending(f => f.Activity?.State == "solo")
            .ThenByDescending(f => f.Row.State == "online").ThenBy(f => f.Row.Name))
            DrawFriend(friend.Row,friend.Activity);
    }

    private async Task Perform(FriendEntry? incoming)
    {
        if (!Connected || sending || lookup != null) return;
        if (incoming == null && Player == null) { await RefreshList(); return; }
        sending = true;
        generation++;
        Query.IsEnabled = Instances.IsEnabled = Lookup.IsEnabled = false;
        Feedback.Text = incoming == null ? "Sending invite…" : "Accepting " + incoming.Name + "…";
        Draw();
        try
        {
            var result = incoming == null
                ? await session!.Add(list!.Account, Player!, lifetime.Token)
                : await session!.Accept(list!.Account, incoming, lifetime.Token);
            list = result;
            Feedback.Text = result.Message;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            session = null;
            list = null;
            Feedback.Text = "Connection lost. Check Friends in Minecraft before retrying.";
        }
        finally
        {
            sending = false;
            Query.IsEnabled = Instances.IsEnabled = true;
            Lookup.IsEnabled = Query.Text.Trim().Length > 0;
            Draw();
            if (incoming != null || popup == null) ShowStatus(Feedback.Text);
        }
    }

    private void BackClick(object sender, RoutedEventArgs e) => back();

    private void AddClick(object sender, RoutedEventArgs e)
    {
        if (sending) return;
        Query.Clear();
        Reset();
        var scroll = new ScrollViewer { Content = SearchPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        popup = dialog(scroll);
        popup.Loaded += (_,_) => Query.Focus();
        popup.ShowDialog();
        scroll.Content = null;
        popup = null;
        lookup?.Cancel();
    }

    private void Reset()
    {
        lookup?.Cancel();
        lookup = null;
        Player = null;
        PlayerName.Text = "Find a player";
        Feedback.Text = Prompt();
        Skin.Source = null;
        Block.Visibility = Visibility.Visible;
        Draw();
        Lookup.IsEnabled = Query.Text.Trim().Length > 0;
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
            Draw();
            Open.IsEnabled = false;
            Feedback.Text = "Loading skin…";
            var skin = await players.Skin(player.Id, current.Token);
            current.Token.ThrowIfCancellationRequested();
            if (skin != null)
            {
                Skin.Source = PlayerPreview.Front(skin);
                Block.Visibility = Visibility.Collapsed;
                AutomationProperties.SetName(Skin, player.Name + " skin");
            }
            Feedback.Text = (skin == null ? "Default skin. " : "") + (Connected ? "Check the name and skin." : "Open Minecraft to invite.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (lookup != current) return;
            if (Player == null) PlayerName.Text = "Player search";
            Feedback.Text = Player != null ? "Skin unavailable. Check the username."
                : ex is IOException ? ex.Message : "Could not reach Minecraft. Check your connection and retry.";
        }
        finally
        {
            if (lookup == current) { lookup = null; Draw(); Lookup.IsEnabled = Query.Text.Trim().Length > 0; }
        }
    }

    private void AdvancedClick(object sender, RoutedEventArgs e) => advanced();

    private async void OpenClick(object sender, RoutedEventArgs e)
    {
        if (Connected)
        {
            if (sender == Play) await RefreshList();
            else await Perform(null);
            return;
        }
        try
        {
            if (Selected != null && FriendSettings.Read(Selected.Profile).Length > 0)
            {
                Status.Text = Feedback.Text = "This instance uses a private directory. Choose Advanced → Turn off to switch to Minecraft Friends.";
                return;
            }
            popup?.Close();
            launch(this, sender == Play ? null : Player);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Status.Text = Feedback.Text = ex.Message; }
    }
}
