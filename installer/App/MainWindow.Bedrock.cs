using System.Windows;

namespace MCoop;

public partial class MainWindow
{
    private async Task ChangeBedrock(Row row, bool enable)
    {
        if (installing || scanning != null || launching) return;
        var prompt = enable
            ? "Install Geyser, Floodgate and the unsigned Windows LAN advertiser for this profile?\n\n" +
              "Use a trusted private network. Geyser can accept Bedrock players whenever you open any world here to LAN. " +
              "Existing Geyser settings are preserved and may need adjustment. Keep the Java host online. " +
              "Some mods require Java clients. Back up your world first."
            : "Move the installer-managed bridge mods and advertiser into MCo-op backups? " +
              "Existing settings, account keys and worlds will stay in place.";
        if (MessageBox.Show(this, $"{row.Name}\n{row.Folder}\n\n{prompt}",
            "Bedrock LAN preview • Java 26.3", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) != MessageBoxResult.Yes) return;
        installing = true;
        Busy(true);
        Message($"Checking Bedrock LAN files for {row.Name}…");
        try
        {
            var roots = Roots;
            await Task.Run(() => Installer.SetBedrock(row.Plan, roots, enable, catalog));
            Message(enable ? "Bedrock tools installed • Launch a test world and check LAN status"
                           : "Bedrock tools moved to MCo-op backups • Settings kept");
        }
        catch (Exception ex)
        {
            Message("Could not change Bedrock LAN. Close Minecraft and check the profile.");
            MessageBox.Show(this, ex.Message, "Bedrock LAN", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        try { result = await Task.Run(() => Scanner.Scan(Roots, catalog: catalog)); }
        catch (Exception ex) { Message($"Rescan failed. {ex.Message}"); }
        finally
        {
            installing = false;
            Busy(false);
            Render();
        }
    }
}
