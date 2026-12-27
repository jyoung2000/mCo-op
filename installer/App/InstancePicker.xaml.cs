using System.Windows;
using System.Windows.Controls;

namespace MCoop;

public partial class InstancePicker : UserControl
{
    internal Button? Choice { get; private set; }

    public InstancePicker()
    {
        InitializeComponent();
        Scene.Source = PixelArt.Panorama("MCo-op");
        Block.Source = PixelArt.Block("26.3");
        Loaded += (_, _) => Create.Focus();
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        Choice = (Button)sender;
        Window.GetWindow(this).DialogResult = true;
    }
}
