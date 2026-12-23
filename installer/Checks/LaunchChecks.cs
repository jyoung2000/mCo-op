using MCoop;

internal static class LaunchChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string prismDir = Path.Combine(root, "Portable Prism");
        const string id = "Adventure & Co-op (2)";
        var folder = Path.Combine(prismDir, "instances", id, ".minecraft");
        var profile = new Profile("Prism Launcher", "Renamed display name", folder, "26.3", "Fabric", "0.20.1", id);
        LaunchRequest Command(Profile p, string name) => ClientLauncher.Command(p, Path.Combine(root, "Programs", name));
        var prism = Command(profile, "prismlauncher.exe");
        check(prism.Direct && prism.Command.ArgumentList.SequenceEqual(["-d", prismDir, "-l", id]),
            "Prism must launch by instance directory, not display name");
        check(!prism.Command.UseShellExecute && prism.Command.Arguments == "", "launch arguments must stay separate");
        var multi = Command(profile with { Launcher = "MultiMC" }, "MultiMC.exe");
        check(multi.Direct && multi.Command.ArgumentList.SequenceEqual(["-d", prismDir, "-l", id]), "MultiMC root and instance");
        check(!Command(profile with { InstanceId = "missing" }, "prismlauncher.exe").Direct, "mismatched directory launched");
        var mod = profile with { Launcher = "Modrinth", InstanceId = "local:ab/ a?b&c" };
        var request = Command(mod, "Modrinth App.exe");
        check(request.Direct && request.Command.ArgumentList.Single() == "modrinth://launch/instance/local%3Aab%2F%20a%3Fb%26c",
            "Modrinth instance ID must remain a single URL segment");
        check(!Command(mod with { InstanceId = null }, "Modrinth App.exe").Direct, "legacy profile ID guessed");
        var at = Command(profile with { Launcher = "ATLauncher" }, "ATLauncher.exe");
        check(at.Direct && at.Command.ArgumentList.Single() == "--launch=" + profile.Name, "ATLauncher command");
        var curse = Command(profile with { Launcher = "CurseForge" }, "CurseForge.exe");
        check(!curse.Direct && curse.Command.ArgumentList.Count == 0, "CurseForge should open for profile selection");
        var store = Command(profile with { Launcher = "Minecraft Launcher" }, "explorer.exe");
        check(!store.Direct && store.Command.ArgumentList.Single() == @"shell:AppsFolder\Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft",
            "Microsoft Store launcher target");
        var official = Command(profile with { Launcher = "Minecraft Launcher" }, "MinecraftLauncher.exe");
        check(!official.Direct && official.Command.ArgumentList.Count == 0, "desktop launcher profile selection");
    }
}
