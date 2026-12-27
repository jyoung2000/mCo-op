using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MCoop;

public partial class JavaFriends
{
    private Guid? expanded;

    private void DrawFriend(FriendEntry row, Activity? activity)
    {
        var card = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(34,47,54)),
            Margin = new Thickness(0,3,0,3) };
        var line = new DockPanel { Margin = new Thickness(14,10,10,10) };
        Inbox.Children.Add(card);
        card.Children.Add(line);
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 400 };
        DockPanel.SetDock(actions,Dock.Right);
        line.Children.Add(actions);
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0) };
        line.Children.Add(label);
        label.Children.Add(new TextBlock { Text = row.Name, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
        string detail = activity?.State switch {
            "coop" => "Hosting co-op", "solo" => "Singleplayer", "playing" => "Playing",
            "menu" => "Main menu", _ => row.State == "online" ? "Online" : "Offline"
        };
        if (activity?.Pack.Length > 0) detail += "  •  " + activity.Pack + "  •  " + activity.Loader;
        if (activity?.Asks == true) detail = "Wants to join your world";
        label.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap,
            Foreground = row.State == "online" || activity?.Pack.Length > 0 ? Brushes.LightGreen : Brushes.LightGray });
        void ButtonFor(string name, string op, bool primary = false)
        {
            var button = new Button { Content = name, IsEnabled = !sending, Padding = new Thickness(10,4,10,4),
                Margin = new Thickness(6,2,0,2), Background = new SolidColorBrush(primary ?
                    Color.FromRgb(57,116,49) : Color.FromRgb(56,75,89)) };
            AutomationProperties.SetName(button,name+" "+row.Name);
            button.Click += async (_,_) => {
                if (op == "more") { expanded = expanded == row.Id ? null : row.Id; Draw(); }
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
                    ButtonFor("Download mods","download");
                    ButtonFor("Join","join",true);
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
