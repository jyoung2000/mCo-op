using System.Diagnostics;
using System.IO;
using System.Windows;

namespace MCoop;

public partial class MainWindow
{
    private readonly RuntimeDock runtimeDock = new();
    private bool editorOpen, importingPack;
    private void ConfigureHost()
    {
        RuntimeSlot.Children.Add(runtimeDock);
        runtimeDock.WindowShown = () => RuntimeLayer.Visibility = Visibility.Visible;
        runtimeDock.PaneEmpty = async () =>
        {
            RuntimeLayer.Visibility = Visibility.Hidden;
            if (importingPack && IsLoaded && !launching && !installing && scanning==null)
            {
                importingPack = false;
                await Refresh();
            }
        };
        runtimeDock.AttachFailed = () =>
        {
            RuntimeLayer.Visibility = Visibility.Hidden;
            Message("Windows could not dock the runtime panel. Check the active window.");
        };
    }

    private void HostRuntime(Process process, string title, bool editing = false)
    {
        PanelHeading(title, editing);
        runtimeDock.Watch(process);
        if (runtimeDock.HasWindow) RuntimeLayer.Visibility = Visibility.Visible;
    }

    private void PanelHeading(string title, bool editing = false)
    {
        RuntimeTitle.Text = title;
        RuntimeNote.Text = editing ? "Close the editor to return to your refreshed library." :
            "Choose Add Microsoft account and follow the Microsoft prompts. The included Prism runtime handles accounts and game downloads.";
    }

    private async void ReturnToLibrary(object sender, RoutedEventArgs e)
    {
        if (editorOpen) runtimeDock.CloseCurrent();
        else
        {
            RuntimeLayer.Visibility = Visibility.Hidden;
            if (!launching && !installing && scanning == null && (importingPack || games.Count == 0))
            {
                importingPack = false;
                await Refresh();
            }
        }
    }

    private void CloseRuntime(object sender, RoutedEventArgs e) => runtimeDock.CloseCurrent();

    private async void LibraryClick(object sender, RoutedEventArgs e)
    {
        if (runtimeDock.HasWindow)
        {
            PanelHeading("Microsoft sign-in");
            RuntimeLayer.Visibility = Visibility.Visible;
            return;
        }
        await OpenIntegrated(null);
    }

    private async Task OpenIntegrated(Profile? profile, PackBuild? import=null)
    {
        if (launching || installing || scanning != null) return;
        launching = true;
        Busy(true);
        try
        {
            var runtime = IntegratedPrism.Default;
            Message(profile == null ? "Preparing the included Prism runtime…" : "Opening the instance editor…");
            if (profile != null)
            {
                if (games.ContainsKey(profile.Folder)) throw new IOException("Close Minecraft before editing this instance.");
                Installer.RequireClosed(profile);
            }
            var request = await Task.Run(() => import!=null ? runtime.ImportCurse(import) :
                profile == null ? runtime.Play() : runtime.Edit(profile));
            if (!IsLoaded) return;
            if (profile != null) Installer.RequireClosed(profile);
            using var process = Process.Start(request.Command) ?? throw new IOException($"Could not open {request.Launcher}.");
            if (import!=null)
            {
                importingPack = true;
                HostRuntime(process, "CurseForge import");
                RuntimeNote.Text = "Finish the import here, then choose ← Instances to install MCo-op on compatible profiles.";
                if (runtimeDock.HasWindow) RuntimeLayer.Visibility = Visibility.Visible;
                return;
            }
            if (profile == null)
            {
                HostRuntime(process, "Microsoft sign-in");
                Message("Complete sign-in in the account panel. Microsoft may open your browser.");
                return;
            }
            editorOpen = true;
            HostRuntime(process, "Edit  •  " + profile.Name, true);
            Message($"Editing {profile.Name}. Close the editor to refresh the library.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new IOException($"The editor closed with code {process.ExitCode}. Check the editor log.");
        }
        catch (Exception ex)
        {
            if (IsLoaded)
            {
                Message(ex.Message);
                MessageBox.Show(this, ex.Message, "MCo-op library", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }
        finally
        {
            if (editorOpen) RuntimeLayer.Visibility = Visibility.Hidden;
            editorOpen = false;
            launching = false;
            if (IsLoaded) { Busy(false); Render(); }
        }
        if (IsLoaded && profile != null) await Refresh();
    }
}
