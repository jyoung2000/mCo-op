using System.Diagnostics;
using Microsoft.Win32;

namespace MCoop;

public sealed record LaunchRequest(ProcessStartInfo Command, bool Direct, string Launcher);

public static class ClientLauncher
{
    private const string MinecraftApp = "Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft";

    // Hand authentication, Java selection, JVM flags and game startup to the owning launcher.
    // Never interpret an executable path or arguments supplied by a modpack.
    public static Profile Recheck(Plan selected, string[] roots, UpdateCatalog catalog)
    {
        if (!selected.CanLaunch) throw new InvalidOperationException("Resolve the setup requirements before launching.");
        var row = Scanner.Scan(roots, only: selected.Profile, catalog: catalog).Plans.SingleOrDefault();
        if (row?.CanLaunch != true) throw new IOException("This profile or its mods changed. Rescan before launching.");
        return row.Profile;
    }

    public static LaunchRequest? Resolve(Profile profile, string? chosen = null)
    {
        string? file = string.IsNullOrWhiteSpace(chosen) ? FindInstalled(profile.Launcher) : chosen;
        if (file == null) return null;
        if (!Path.IsPathFullyQualified(file) || !File.Exists(file) || !Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose the installed Windows launcher executable.");
        return Command(profile, file);
    }

    internal static LaunchRequest Command(Profile profile, string file)
    {
        var exe = Path.GetFileName(file).ToLowerInvariant();
        var start = new ProcessStartInfo(file) { WorkingDirectory = Path.GetDirectoryName(file)!, UseShellExecute = false };
        string launcher = profile.Launcher;
        bool direct = false;
        switch (launcher)
        {
            case "Prism Launcher" or "MultiMC" or "Prism / MultiMC" when exe is "prismlauncher.exe" or "multimc.exe":
                launcher = exe == "multimc.exe" ? "MultiMC" : "Prism Launcher";
                var instance = Directory.GetParent(profile.Folder);
                var instances = instance?.Parent;
                if (instance != null && instance.Name == profile.InstanceId &&
                    instances?.Name.Equals("instances", StringComparison.OrdinalIgnoreCase) == true &&
                    instances.Parent is {} data)
                {
                    start.ArgumentList.Add("-d");
                    start.ArgumentList.Add(data.FullName);
                    start.ArgumentList.Add("-l");
                    start.ArgumentList.Add(instance.Name);
                    direct = true;
                }
                break;
            case "Modrinth" when exe is "modrinth app.exe" or "modrinth.exe":
                if (profile.InstanceId is { Length: > 0 } id && id is not "." and not "..")
                {
                    start.ArgumentList.Add("modrinth://launch/instance/" + Uri.EscapeDataString(id));
                    direct = true;
                }
                break;
            case "ATLauncher" when exe == "atlauncher.exe":
                start.ArgumentList.Add("--launch=" + profile.Name);
                direct = true;
                break;
            case "Minecraft Launcher" when exe == "explorer.exe":
                start.ArgumentList.Add(@"shell:AppsFolder\" + MinecraftApp);
                break;
        }
        return new(start, direct, launcher);
    }

    // Limit parallel compilation on 26.3 for Iris and managed display launches.
    // Prism passes JDK_JAVA_OPTIONS to its Java child. Never edit global Java or instance settings.
    public static void ConfigureGraphics(Profile profile,LaunchRequest request,bool managedDisplay=false)
    {
        if(!request.Direct || profile.Game!="26.3" || (!managedDisplay && Tweaks.ShaderLoader(profile)!="iris")) return;
        var env=request.Command.Environment;
        const string name="JDK_JAVA_OPTIONS";
        if(env.TryGetValue(name,out var existing) && existing?.Contains("-Dmax.bg.threads=")==true) return;
        env[name]=string.IsNullOrWhiteSpace(existing)?"-Dmax.bg.threads=1":existing+" -Dmax.bg.threads=1";
    }

    private static string? Registered(string scheme, params string[] executables)
    {
        using var key = Registry.ClassesRoot.OpenSubKey($@"{scheme}\shell\open\command");
        if (key?.GetValue(null) is not string command) return null;
        command = command.Trim();
        string file = command.StartsWith('"') ? command.Split('"')[1] : command.Split(' ')[0];
        return executables.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase) &&
            Path.IsPathFullyQualified(file) && File.Exists(file) ? file : null;
    }

    private static string? FindInstalled(string launcher)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programs86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static string? First(params string[] candidates) => candidates.FirstOrDefault(File.Exists);
        string? Prism() => Registered("prismlauncher", "prismlauncher.exe") ??
            First(Path.Combine(local, "Programs", "PrismLauncher", "prismlauncher.exe"),
                Path.Combine(programs, "PrismLauncher", "prismlauncher.exe"));
        string? MultiMC() => First(Path.Combine(roaming, "MultiMC", "MultiMC.exe"),
            Path.Combine(home, "MultiMC", "MultiMC.exe"), Path.Combine(programs, "MultiMC", "MultiMC.exe"));

        switch (launcher)
        {
            case "Prism Launcher": return Prism();
            case "MultiMC": return MultiMC();
            case "Prism / MultiMC": return Prism() ?? MultiMC();
            case "Modrinth": return Registered("modrinth", "Modrinth App.exe", "Modrinth.exe") ??
                First(Path.Combine(local, "Modrinth App", "Modrinth App.exe"),
                    Path.Combine(programs, "Modrinth App", "Modrinth App.exe"));
            case "ATLauncher": return First(Path.Combine(roaming, "ATLauncher", "ATLauncher.exe"),
                Path.Combine(local, "Programs", "ATLauncher", "ATLauncher.exe"), Path.Combine(programs, "ATLauncher", "ATLauncher.exe"));
            case "CurseForge": return Registered("curseforge", "CurseForge.exe") ??
                First(Path.Combine(local, "Programs", "CurseForge", "CurseForge.exe"),
                    Path.Combine(programs, "CurseForge", "CurseForge.exe"),
                    Path.Combine(programs86, "CurseForge", "CurseForge.exe"));
            case "Minecraft Launcher":
                using (var store = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages"))
                {
                    if (store?.GetSubKeyNames().Any(name => name.StartsWith("Microsoft.4297127D64EC6_", StringComparison.OrdinalIgnoreCase)) == true)
                        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                }
                return First(Path.Combine(programs86, "Minecraft Launcher", "MinecraftLauncher.exe"),
                    Path.Combine(programs, "Minecraft Launcher", "MinecraftLauncher.exe"),
                    Path.Combine(local, "Programs", "Minecraft Launcher", "MinecraftLauncher.exe"));
            default: return null;
        }
    }
}
