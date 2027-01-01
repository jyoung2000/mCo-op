using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace MCoop;

public sealed record ClientAddon(string Group,string Feature,string Name,string Id);

public partial class TweakPage
{
    // Modrinth project IDs fix the publisher. The browser checks releases for this instance.
    private static readonly ClientAddon[] Extras=[
        new("HUD", "Boss bar size", "Bossbar Tweaks", "l7WgyW5u"),
        new("HUD", "Combo display", "Combo Counter", "k2BOKSPn"),
        new("HUD", "Custom F3", "BetterF3", "8shC1gFX"),
        new("HUD", "Mini debug HUD", "MiniHUD", "UMxybHE8"),
        new("HUD", "TPS estimate", "TPS HUD", "2UeET9aA"),
        new("HUD", "Armor bar", "Detail Armor Bar", "hAt6ty93"),
        new("HUD", "Food preview", "AppleSkin", "EsAfCjCV"),
        new("HUD", "Scoreboard", "Scoreboard Overhaul", "2YIQkF2v"),
        new("HUD", "Block & entity info", "Jade 🔍", "nvQzSEkH"),
        new("HUD", "Horse health", "Better Mount HUD", "kqJFAPU9"),
        new("HUD", "Waypoints", "Xaero's Minimap", "1bokaNcj"),
        new("HUD", "World map", "Xaero's World Map", "NcUtCpym"),
        new("HUD", "Team map", "JourneyMap", "lfHFW1mp"),
        new("HUD", "Totem pops", "TotemCounter", "T9R7YTnA"),
        new("HUD", "HUD height", "Raised", "nCQRBEiR"),
        new("Gameplay", "Auto perspective", "Nimble", "Q5UvqqQd"),
        new("Gameplay", "Drop prevention", "Lock & Order", "W9fixfxJ"),
        new("Gameplay", "Elytra swap", "Elytra Swapper", "vITmEkpU"),
        new("Gameplay", "Hitbox colors", "Combat Hitboxes", "geGZinIB"),
        new("Gameplay", "UHC overlay", "Dropped Item Tweaks", "8sg2XRWF"),
        new("Gameplay", "Player animations", "Not Enough Animations", "MPCX6s5C"),
        new("Gameplay", "Viewmodel", "Viewmodel Changer", "ysaoagsq"),
        new("Gameplay", "First person body", "First-person Model", "H5XMjpHi"),
        new("Gameplay", "Perspective", "Freelook", "g4pR0Fmy"),
        new("Gameplay", "Camera motion", "Camera Overhaul", "m0oRwcZx"),
        new("Gameplay", "Damage tilt", "BetterHurtCam", "o4y0N2hu"),
        new("Gameplay", "Chat macros", "Chat Utils", "zGnK8V4w"),
        new("Gameplay", "Inventory locks", "Inventory Profiles Next", "O7RBXm3n"),
        new("Gameplay", "Elytra slot", "Elytra-Slot", "mlbhj1OD"),
        new("Gameplay", "Durability tooltip", "Durability Tooltip", "smUP7V3r"),
        new("Gameplay", "Shulker tooltips", "Shulker Box Tooltip", "2M01OLQq"),
        new("Gameplay", "Mouse tweaks", "Mouse Tweaks", "aC3cM3Vq"),
        new("Gameplay", "Inventory shortcuts", "Tweakeroo", "t5wuYk45"),
        new("Gameplay", "Hotbar animation", "Smooth Swapping", "ydZic5r4"),
        new("Gameplay", "Item pickup", "Item Highlighter", "cVNW5lr6"),
        new("Visuals", "Color saturation", "ColorSaturation (Color Boost)", "fLNnSWgM"),
        new("Visuals", "Clear water", "Clear Water/Lava/PowderSnow", "UFRJve4V"),
        new("Visuals", "Dark mode", "Mindful Darkness", "pzCY6C3e"),
        new("Visuals", "Enchantment glint", "Custom Glint", "FH4YDbIf"),
        new("Visuals", "Fog density", "Simple Fog Control", "Glp1bwYc"),
        new("Visuals", "Block outline", "White Block Outline", "UUje8MEt"),
        new("Visuals", "Brightness", "Gamma Utils (Fullbright)", "wdLuzzEP"),
        new("Visuals", "Fog controls", "Sodium Extra", "PtjYWJkn"),
        new("Visuals", "Time changer", "PolyTime (Time Changer)", "m3kNp1iP"),
        new("Visuals", "Weather changer", "Weather Changer", "nhSHTGyl"),
        new("Visuals", "Item physics", "ItemPhysic Lite", "OuyCgP8t"),
        new("Visuals", "Motion blur", "Motion Blur", "Qbkde6rq"),
        new("Visuals", "Dynamic lights", "LambDynamicLights - Dynamic Lights", "yBW8D80W"),
        new("Visuals", "Loot beams", "Loot Beams: Relooted!", "QWTmZu53"),
        new("Visuals", "Custom FOV", "Custom FOV", "HcQm24Te"),
        new("Visuals", "3D skin layers", "3D Skin Layers", "zV5r3pPn"),
        new("Visuals", "Particles", "Visuality", "rI0hvYcd"),
        new("Visuals", "Connected textures", "Continuity", "1IjD5062"),
        new("Visuals", "Shader loader", "Iris Shaders", "YL57xq9U"),
        new("Visuals", "Zoom controls", "Zoomify (Zoom)", "w7ThoJFB"),
        new("Utility", "Log cleanup", "Log Cleaner", "hwRo6mwQ"),
        new("Utility", "Cross-server chat", "InterChat", "QRVT6oJQ"),
        new("Utility", "Voice chat", "Simple Voice Chat", "9eGKb6K1"),
        new("Utility", "Discord presence", "CraftPresence", "DFqQfIBR"),
        new("Utility", "Custom chat", "Chat Patches", "MOqt4Z5n"),
        new("Utility", "Chat portraits", "Chat Heads", "Wb5oqrBJ"),
        new("Utility", "Chat translation", "Chat Translation", "OvYCO8RT"),
        new("Utility", "World backups", "Simple Backups", "fzSKSXVK"),
        new("Utility", "Keybind search", "Controlling", "xv94TkTM"),
        new("Utility", "Controller", "Controlify (Controller support)", "DOUdJVEm"),
        new("Utility", "Advancements", "Better Advancements", "Q2OqKxDG"),
        new("Utility", "Statistics", "Better Statistics Screen", "n6PXGAoM"),
        new("Utility", "Sound filters", "Sound Physics Remastered", "qyVF9oeo"),
        new("Utility", "Sound levels", "Sound Controller", "uY9zbflw"),
        new("Utility", "Footsteps", "Presence Footsteps", "rcTfTZr3"),
        new("Utility", "Screenshot viewer", "Screenshot Viewer", "laNoi025"),
        new("Utility", "Mod settings", "Mod Menu", "mOgUt4GM"),
        new("Utility", "Entity culling", "Entity Culling", "NNAgCjsB"),
        new("Utility", "Dynamic FPS", "Dynamic FPS", "LQ3K71Q1"),
        new("Utility", "Rendering", "Sodium", "AANobbMI"),
    ];

    private void ModLibrary()
    {
        Heading.Text="Client mods  •  "+Extras.Length+" optional projects";
        Hint.Text="Open a project to check releases for Minecraft "+Current.Game+" on "+Current.Loader+".";
        Art.Source=PixelArt.Panorama("Client mods");
        Emblem.Source=PixelArt.Glyph("mods");
        Feedback.Text="Review files and dependencies before installing. Some features also need server support.";
        ScopeNote.Text="Installs apply only to the selected instance.";
        var supported=Current.Loader is "Fabric" or "NeoForge" or "Forge" or "Cleanroom";
        if(!supported) Feedback.Text="Choose a modded instance under Apply to.";
        Fields.Margin=new Thickness(0,0,5,0);
        var bar=new DockPanel { Margin=new Thickness(0,0,0,6) };
        var query=new TextBox {Height=34,MinWidth=130,VerticalContentAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(query,"Find client mods");
        var groups=new WrapPanel();
        bar.Children.Add(groups);
        bar.Children.Add(new TextBlock {Text="Search",Foreground=Brushes.Wheat,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,9,0)});
        bar.Children.Add(query);
        var container=new StackPanel();
        DockPanel.SetDock(bar,Dock.Top);
        var body=new DockPanel();
        body.SetBinding(HeightProperty,new System.Windows.Data.Binding("ViewportHeight"){Source=Scroll});
        body.Children.Add(bar);
        var list=new ScrollViewer {Content=container,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        body.Children.Add(list);
        Fields.Children.Add(body);
        string selected="All";
        void Refresh()
        {
            foreach(Button b in groups.Children)
                b.Background=ColorOf((string)b.Content==selected?"#37744B":"#35464E");
            container.Children.Clear();
            list.ScrollToHome();
            var filter=query.Text.Trim();
            var items=Extras.Where(a=>(selected=="All" || selected==a.Group) &&
                (a.Feature+" "+a.Name).Contains(filter,StringComparison.OrdinalIgnoreCase));
            foreach(var group in items.GroupBy(a=>a.Group))
            {
                var header=Text(group.Key.ToUpperInvariant());
                header.Foreground=Brushes.LightSkyBlue;
                container.Children.Add(header);
                var cards=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
                container.Children.Add(cards);
                foreach(var addon in group)
                {
                    var panel=new DockPanel();
                    panel.Children.Add(PixelArt.MenuIcon(group.Key switch {
                        "HUD"=>"hud","Gameplay"=>"keys","Visuals"=>"shader",_=>"settings"},24));
                    var arrow=new TextBlock { Text="›", Margin=new Thickness(10,0,0,0),Foreground=Brushes.LightSkyBlue,VerticalAlignment=VerticalAlignment.Center };
                    DockPanel.SetDock(arrow,Dock.Right);
                    panel.Children.Add(arrow);
                    var labels=new StackPanel();
                    labels.Children.Add(new TextBlock { Text=addon.Feature,Foreground=Brushes.LightGreen,FontWeight=FontWeights.Bold });
                    labels.Children.Add(new TextBlock { Text=addon.Name,Foreground=Brushes.White,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis });
                    panel.Children.Add(labels);
                    var card=new Button {Content=panel,Margin=new Thickness(0,0,6,6),Background=ColorOf("#293D48"),
                        HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,6,10,6),
                        IsEnabled=supported,ToolTip="Check "+addon.Name+" on Modrinth"};
                    AutomationProperties.SetName(card,addon.Feature);
                    card.Click+=(_,_)=>browse([Current],ContentKind.Mod,false,addon);
                    cards.Children.Add(card);
                }
            }
            if(container.Children.Count==0) container.Children.Add(Text("No matches. Try a different name or group."));
        }
        foreach(string name in Extras.Select(a=>a.Group).Distinct().Prepend("All"))
        {
            var b=new Button {Content=name,Margin=new Thickness(0,0,5,0),Padding=new Thickness(8,1,8,1),MinHeight=34};
            b.Click+=(_,_)=>{selected=name;Refresh();};
            groups.Children.Add(b);
        }
        query.TextChanged+=(_,_)=>Refresh();
        Refresh();
    }
}
