using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MCoop;

public partial class JavaFriends
{
    private Guid? expanded;
    internal Func<string,Task>? PackInstalled;
    private readonly HashSet<string> saved = new();
    private readonly HashSet<string> pending = new();
    private static string PackKey(Activity activity) => activity.Release is { } p
        ? $"{p.Provider}/{p.Project}/{p.Version}/{activity.Loader}/{activity.Game}" : activity.Hash;

    private async Task DownloadPack(FriendEntry row, Activity activity)
    {
        if (Selected == null || sending) return;
        string key = PackKey(activity);
        if (activity.Release == null && activity.Ready != activity.Hash)
        {
            pending.Add(key);
            await FriendAction(row,activity,"download");
            return;
        }
        pending.Remove(key);
        var profile = Selected.Profile;
        sending = true;
        generation++;
        Instances.IsEnabled = false;
        ShowStatus("Downloading " + activity.Pack + "…");
        var progress = new Progress<string>(message => { if (sending) ShowStatus(message); });
        try
        {
            string root = IntegratedPrism.Default.Library;
            string folder = await Task.Run(() => activity.Release != null
                ? new PackCatalog().InstallFriendPack(activity,root,progress,lifetime.Token)
                : GuestInstance.Create(profile,activity,root,lifetime.Token));
            saved.Add(key);
            if (PackInstalled != null) await PackInstalled(folder);
            ShowStatus("Saved to Instances • " + System.IO.Path.GetFileName(folder));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowStatus(ex is System.IO.IOException ? ex.Message : "Could not install this pack. Check the connection and try again.");
        }
        finally
        {
            sending = false;
            Instances.IsEnabled = true;
            Draw();
        }
    }

    private void DrawFriend(FriendEntry row, Activity? activity)
    {
        var card = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(34,47,54)),
            Margin = new Thickness(0,3,0,3) };
        var line = new DockPanel { Margin = new Thickness(14,10,10,10) };
        Inbox.Children.Add(card);
        card.Children.Add(line);
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 476 };
        DockPanel.SetDock(actions,Dock.Right);
        line.Children.Add(actions);
        line.Children.Add(PixelArt.MenuIcon("person",36));
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0) };
        line.Children.Add(label);
        label.Children.Add(new TextBlock { Text = row.Name, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
        string detail = activity?.State switch {
            "coop" => "Hosting co-op", "solo" => "Singleplayer", "playing" => "Playing",
            "menu" => "Main menu", _ => row.State == "online" ? "Online" : "Offline"
        };
        if (activity?.Asks == true) detail = "Wants to join your world";
        label.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap,
            Foreground = row.State == "online" || activity?.Pack.Length > 0 ? Brushes.LightGreen : Brushes.LightGray });
        if (activity is { State: "solo" or "coop", WorldName: { } world } && !string.IsNullOrWhiteSpace(world))
        {
            var name = new TextBlock { Text = "World  •  " + world, FontSize = 16, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.LightSkyBlue, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,0) };
            AutomationProperties.SetName(name, row.Name + " is playing in " + world);
            label.Children.Add(name);
        }
        if (activity?.Pack.Length > 0)
        {
            string loader = activity.Loader.Equals("neoforge",StringComparison.OrdinalIgnoreCase) ? "NeoForge" : "Fabric";
            string version = activity.Release is { } pack ? $"  •  {pack.Version}" : "";
            label.Children.Add(new TextBlock { Text = activity.Pack + version, FontSize = 15,
                Foreground = Brushes.Wheat, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,0) });
            label.Children.Add(new TextBlock { Text = $"Minecraft {activity.Game}  •  {loader} {activity.Release?.Loader}",
                TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightGray });
        }
        void ButtonFor(string name, string op, bool primary = false)
        {
            var button = new Button { Content = name, IsEnabled = !sending && op != "saved", Padding = new Thickness(9,4,9,4),
                Margin = new Thickness(6,2,0,2), Background = new SolidColorBrush(primary ?
                    Color.FromRgb(57,116,49) : Color.FromRgb(56,75,89)) };
            AutomationProperties.SetName(button,name+" "+row.Name);
            if (op == "pack") button.ToolTip = activity?.Release is { } source
                ? $"Install this {source.Provider} release without joining."
                : "Save the host’s mod jars as a separate instance without joining. Custom settings are excluded.";
            if (op == "join") button.ToolTip = "Match the host’s active mods, then join. Review new code before running.";
            button.Click += async (_,_) => {
                if (op == "more") { expanded = expanded == row.Id ? null : row.Id; Draw(); }
                else if (op == "pack") await DownloadPack(row,activity!);
                else if (op == "play") RunGuest?.Invoke(Selected!.Profile,row,activity!,list!.Account);
                else await FriendAction(row,activity,op);
            };
            actions.Children.Add(button);
        }
        if (activity == null)
        {
            ButtonFor("Copy code","pair");
            ButtonFor("Paste code","paste",true);
        }
        else
        {
            if (activity.Asks) ButtonFor("Allow join","allow",true);
            if (activity.Release != null || activity.State == "coop" && activity.Hash.Length == 64)
            {
                string key = PackKey(activity);
                if (saved.Contains(key)) ButtonFor("Pack saved","saved");
                else ButtonFor("Download modpack","pack");
                if (!sending && activity.Ready == activity.Hash && pending.Remove(key))
                    Dispatcher.InvokeAsync(() => DownloadPack(row,activity));
            }
            if (activity.State == "solo") ButtonFor("Request to join","ask",true);
            if (activity.State == "coop" && activity.Hash.Length == 64)
            {
                if (activity.Ready == activity.Hash)
                {
                    try
                    {
                        var files = GuestInstance.Review(Selected!.Profile,activity.Hash);
                        card.Children.Add(new TextBlock { Margin = new Thickness(14,0,14,8), Foreground = Brushes.Wheat,
                            Text = $"Only continue if you trust {row.Name}. This runs {files.Length} mods in a separate instance.",
                            TextWrapping = TextWrapping.Wrap });
                        card.Children.Add(new Expander { Header = "Review files", Margin = new Thickness(14,0,14,10),
                            Content = new TextBlock { Text = string.Join("\n", files), TextWrapping = TextWrapping.Wrap } });
                        ButtonFor("Run & join","play",true);
                    }
                    catch (Exception) { label.Children.Add(new TextBlock { Text = "Mod list unavailable.", Foreground = Brushes.Wheat }); }
                }
                else {
                    ButtonFor("Download mods & join","join",true);
                }
            }
            if (activity.Progress.Length > 0)
                label.Children.Add(new TextBlock { Text = activity.Progress, Foreground = Brushes.Wheat, TextWrapping = TextWrapping.Wrap });
            if (expanded == row.Id) { ButtonFor("Copy code","copy"); ButtonFor("Unlink","unlink"); }
            ButtonFor("…","more");
        }
    }

    private async Task FriendAction(FriendEntry row, Activity? activity, string op)
    {
        if (sending || !Connected || Selected == null) return;
        sending = true;
        generation++;
        Instances.IsEnabled = false;
        try
        {
            string value = op == "paste" ? Clipboard.GetText().Trim() : activity?.Session ?? "";
            if (op == "paste" && (value.Length > 160 || !value.StartsWith("mc1.",StringComparison.Ordinal)))
            {
                ShowStatus("Copy the private code from " + row.Name + " first.");
                return;
            }
            var result = await session!.Action(list!.Account,row,op,value,lifetime.Token);
            list = result;
            if (result.Message.StartsWith("mc1.",StringComparison.Ordinal))
            {
                Clipboard.SetText(result.Message);
                ShowStatus("Private code copied. Send it only to " + row.Name + " to paste once.");
            }
            else ShowStatus(result.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ShowStatus("Check the game connection and clipboard, then refresh.");
        }
        finally { sending = false; Instances.IsEnabled = true; Draw(); }
    }
}
