using System.Diagnostics;
using System.IO;
using System.Windows;

namespace MCoop;

public partial class MainWindow
{
    private async void LibraryClick(object sender, RoutedEventArgs e) => await OpenIntegrated(null);

    private async Task OpenIntegrated(Profile? profile)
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
            var request = await Task.Run(() => profile == null ? runtime.Play() : runtime.Edit(profile));
            if (!IsLoaded) return;
            if (profile != null) Installer.RequireClosed(profile);
            using var process = Process.Start(request.Command) ?? throw new IOException($"Could not open {request.Launcher}.");
            if (profile == null)
            {
                Message("Use the included Prism window to sign in and manage your library. Rescan after importing or renaming an instance.");
                return;
            }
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
            launching = false;
            if (IsLoaded) { Busy(false); Render(); }
        }
        if (IsLoaded && profile != null) await Refresh();
    }
}
