using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MCoop;

public partial class MainWindow
{
    private IEnumerable<Plan> BatchProfiles => IdleProfiles.Where(p => PrismInstances.Matches(p, ProfileSearch.Text));
    private void SearchProfiles(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded || scanning != null || installing || launching) return;
        Render();
        Results.ScrollToHome();
    }

    private void ClearProfileSearch(object sender, RoutedEventArgs e)
    {
        ProfileSearch.Clear();
        ProfileSearch.Focus();
    }

    private string? prismRoot;
    private async void ChooseInstanceClick(object sender, RoutedEventArgs e)
    {
        if (installing || launching || scanning != null) return;
        var picker = new InstancePicker();
        var window = Dialog("New instance", picker, 580, 460);
        window.SizeToContent = SizeToContent.Height;
        window.MaxHeight = SystemParameters.WorkArea.Height - 30;
        window.MinWidth = 550;
        window.Width = Math.Min(window.Width, SystemParameters.WorkArea.Width - 20);
        if (window.ShowDialog() != true) return;
        if (picker.Choice == picker.Create) NewInstanceClick(sender, e);
        else await ShowPacks(picker.Choice == picker.Import);
    }

    private async void NewInstanceClick(object sender, RoutedEventArgs e)
    {
        if (installing || launching || scanning != null) return;
        var root = prismRoot ?? (arguments is ["--new-instance", var folder] ? folder :
            IntegratedPrism.Default.Library);
        var surface = new StackPanel { Margin = new Thickness(18) };
        var panel = new Border { Background = new SolidColorBrush(Color.FromRgb(42, 41, 47)), Child = surface,
            BorderThickness = new Thickness(3), BorderBrush = Brushes.Black, Margin = new Thickness(14) };
        var view = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var dialog = Dialog("New instance", view, 690, 618);
        dialog.Width = Math.Min(dialog.Width, SystemParameters.WorkArea.Width - 20);
        var heading = new StackPanel { Orientation = Orientation.Horizontal };
        heading.Children.Add(new Image { Source = PixelArt.Block("26.3"), Width = 42, Height = 42, Margin = new Thickness(0,0,12,0) });
        heading.Children.Add(new TextBlock { Text = "Create an instance", Style = (Style)FindResource("Title") });
        surface.Children.Add(heading);

        TextBlock Label(string text)
        {
            var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Wheat,
                Margin = new Thickness(0,12,0,5), FontWeight = FontWeights.SemiBold };
            surface.Children.Add(label);
            return label;
        }
        static TextBox Field(string value, string label)
        {
            var box = new TextBox { Text = value, Padding = new Thickness(9,5,9,5), Height = 36,
                Foreground = Brushes.Ivory, CaretBrush = Brushes.White, VerticalContentAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(23,23,28)), BorderThickness = new Thickness(2),
                BorderBrush = Brushes.DimGray };
            AutomationProperties.SetName(box, label);
            return box;
        }
        Label("Instance name");
        var name = Field("My Co-op World", "Instance name");
        name.MaxLength = 56;
        surface.Children.Add(name);
        Label("Choose a starting point");
        var choices = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = 4 };
        surface.Children.Add(choices);
        var version = new Button { Background=new SolidColorBrush(Color.FromRgb(52,83,104)), HorizontalContentAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,8,0,0), Height = 36 };
        surface.Children.Add(version);
        var info = Label("");
        info.MinHeight = 52;
        info.Foreground = Brushes.PaleGreen;
        var presets = new List<Button>();
        InstanceType selected = PrismInstances.Clean;
        int mode = 0;
        void Select(int index)
        {
            mode = index;
            selected = index switch { 1 => PrismInstances.Bridge, 3 => PrismInstances.Vanilla, _ => PrismInstances.Clean };
            for (int i = 0; i < presets.Count; i++) presets[i].Background = new SolidColorBrush(i == mode
                ? Color.FromRgb(65,115,46) : Color.FromRgb(81,82,92));
            version.Content = selected.Label + (index == 2 ? "   ▼" : "");
            version.IsEnabled = index == 2;
            info.Text = index switch
            {
                0 => "Latest supported co-op version. Just MCo-op on NeoForge with vanilla gameplay. Choose Bedrock LAN to host Bedrock guests.",
                1 => "Vanilla gameplay with MCo-op, Geyser, Floodgate and the Windows LAN helper. Use a trusted network. Any world opened to LAN can accept Bedrock guests.",
                2 => "Select a supported game and loader above. MCo-op and any required Fabric API are included. Add your own mods to this instance later.",
                _ => "Latest vanilla release at build time. No mods or co-op features. For cross-play choose Bedrock LAN."
            };
        }
        foreach (string label in new[] { "MCo-op only", "Bedrock LAN", "Custom", "Vanilla" })
        {
            int index = presets.Count;
            var button = new Button { Content = label, FontSize = 14, Height = 38, Padding = new Thickness(3), Margin = new Thickness(1) };
            button.Click += (_,_) => Select(index);
            choices.Children.Add(button);
            presets.Add(button);
        }
        Select(0);
        version.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = version, Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
                MinWidth=version.ActualWidth, Background = new SolidColorBrush(Color.FromRgb(22,35,45)),BorderBrush=Brushes.SlateGray };
            foreach (var type in PrismInstances.Modded)
            {
                var option = new MenuItem { Header = (type==selected?"✓  ":"   ")+type.Label, Foreground=type==selected?Brushes.LightGreen:Brushes.White, Style = (Style)FindResource("ProfileAction") };
                System.Windows.Automation.AutomationProperties.SetName(option,type.Label);
                option.Click += (_,_) => { selected = type; version.Content = type.Label + "   ▼"; };
                menu.Items.Add(option);
            }
            menu.IsOpen = true;
        };
        Label("Library folder");
        var path = Field(root, "Prism data folder");
        var location = new DockPanel();
        var browse = new Button { Content = "Browse…", Margin = new Thickness(6,0,0,0), Padding = new Thickness(10,3,10,3) };
        browse.Click += (_,_) =>
        {
            var picker = new OpenFolderDialog {Title = "Choose the Prism Launcher data folder"};
            if (picker.ShowDialog(dialog) == true) path.Text = picker.FolderName;
        };
        DockPanel.SetDock(browse, Dock.Right);
        location.Children.Add(browse);
        location.Children.Add(path);
        surface.Children.Add(location);
        var note = Label("");
        void DescribeFolder()
        {
            bool builtIn = path.Text.Trim().TrimEnd('\\', '/').Equals(IntegratedPrism.Default.Library, StringComparison.OrdinalIgnoreCase);
            note.Text = builtIn
                ? "Sign in with Microsoft here. Java and game files download automatically. MCo-op is included unless you choose Vanilla."
                : "External library. Use the matching launcher for this folder, or choose MCo-op library for the included editor and sign-in.";
        }
        var reset = new Button { Content = "MCo-op library", Margin = new Thickness(6,0,0,0), Padding = new Thickness(10,3,10,3) };
        DockPanel.SetDock(reset, Dock.Right);
        location.Children.Insert(0, reset);
        reset.Click += (_,_) => path.Text = IntegratedPrism.Default.Library;
        path.TextChanged += (_,_) => DescribeFolder();
        DescribeFolder();
        note.Foreground = Brushes.LightGray;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,12,0,0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 96, Margin = new Thickness(0,0,8,0) };
        var create = new Button { Content = "Create instance", Height = 40, Width = 180, IsDefault = true, Background = new SolidColorBrush(Color.FromRgb(64,119,44)) };
        actions.Children.Add(cancel);
        actions.Children.Add(create);
        surface.Children.Add(actions);
        string? created = null;
        bool writing = false;
        dialog.Closing += (_, args) => { if (writing) args.Cancel = true; };
        create.Click += async (_,_) =>
        {
            if (writing) return;
            writing = true;
            surface.IsEnabled = false;
            note.Foreground = Brushes.Wheat;
            note.Text = "Creating a separate profile and checking its files…";
            var data = path.Text.Trim();
            var title = name.Text.Trim();
            try { created = await Task.Run(() => PrismInstances.Create(data, title, selected)); }
            catch (Exception ex) { note.Text = ex.Message; note.Foreground = Brushes.LightSalmon; }
            finally { writing = false; surface.IsEnabled = true; }
            if (created != null) { prismRoot = data; dialog.DialogResult = true; }
        };
        dialog.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        if (dialog.ShowDialog() != true || created == null) return;
        filter = "All";
        added.Add(created);
        added.Add(Directory.GetParent(created)!.FullName);
        ProfileSearch.Text = name.Text.Trim();
        await Refresh();
        if (result.Plans.Any(p => p.Profile.Folder.StartsWith(created + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            Message(Directory.GetParent(created)!.FullName.Equals(IntegratedPrism.Default.Instances, StringComparison.OrdinalIgnoreCase)
                ? $"Created {name.Text.Trim()}  •  Choose Launch to play or ••• to edit."
                : $"Created {name.Text.Trim()}  •  Restart your external launcher if its list was open.");
    }
}
