using System.Text.Json;
using MCoop;

internal static class DiscoveryChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var drive = Path.Combine(root, "Discovery");
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(drive, name)).FullName;
        void Json(string directory, string name, object value) =>
            File.WriteAllText(Path.Combine(Folder(directory), name), JsonSerializer.Serialize(value));

        const string launcher = "Games/Official";
        File.WriteAllText(Path.Combine(Folder(launcher), "launcher_profiles.json"), "{");
        foreach (string game in new[] { "26.3", "1.21.1", "1.20.1", "1.12.2", "1.7.10", "26w31a", "b1.7.3" })
            Json($"{launcher}/versions/{game}", game + ".json", new { id = game });
        File.WriteAllBytes(Path.Combine(Folder($"{launcher}/versions/1.4.7"), "1.4.7.jar"), []);
        Json($"{launcher}/versions/fabric", "fabric.json", new { id = "fabric", inheritsFrom = "1.20.1",
            libraries = new[] { new { name = "net.fabricmc:fabric-loader:0.20.1" } } });
        Json("PrismLauncher/instances/Empty", "mmc-pack.json",
            new { components = new[] { new { uid = "net.minecraft", version = "26.3" } } });
        Json("MultiMC/instances/Vanilla", "mmc-pack.json",
            new { components = new[] { new { uid = "net.minecraft", version = "1.12.2" } } });
        Folder("MultiMC/instances/Vanilla/.minecraft");
        Json("Other/Curse", "minecraftinstance.json", new { gameVersion = "1.20.1" });
        Json("Other/AT", "instance.json", new { launcher = new { minecraftVersion = "1.12.2", name = "AT" } });
        Json("Other/Modrinth", "profile.json", new { metadata = new { game_version = "1.21.1", loader = "vanilla" } });
        Json("saves/ignore", "minecraftinstance.json", new { gameVersion = "26.3" });
        Json("Other/ignore", "profile.json", new { unrelated = true });
        File.WriteAllText(Path.Combine(Folder("ModrinthApp"), "app.db"), "");
        Json("ModrinthApp/meta/versions/26.3", "26.3.json", new { id = "26.3" });
        Json("build-logs/test", "minecraftinstance.json", new { gameVersion = "26.3" });
        var roots = Scanner.FindLaunchers([drive], CancellationToken.None);
        check(roots.Length == 6, $"wide discovery returned {roots.Length} roots");
        var portable = Folder("Custom pack/Prism/instances");
        check(Scanner.PortableInstances(drive).Single() == portable, "missed private Prism installation");
        var scan = Scanner.Scan(roots);
        check(scan.Notices.Count == 1 && scan.Plans.Count == 14, "broken launcher file hid installed versions");
        check(scan.Plans.Count(p => p.Profile.Loader == "Vanilla") == 12, "vanilla profiles or snapshots missing");
        check(scan.Plans.Count(p => p.Incompatible && !p.CanInstall) == 13, "vanilla installation offered");
        check(scan.Plans.Single(p => p.Profile.Name == "26.3").Detail.Contains("Fabric 0.20.1+"), "no loader guidance");
        check(scan.Plans.Single(p => p.Profile.Name == "Empty").Detail.Contains("Launch this instance"),
            "uninitialized Prism profile hidden");
        check(scan.Plans.Single(p => p.Profile.Name == "1.4.7").Profile.SetupIssue != null, "jar-only version hidden");
        var ready = InstallBatch.Targets(scan.Plans, false);
        check(ready.Length == 1 && ready[0].Profile.Name == "fabric", "invalid bulk target");
        var folder = ready[0].Profile.Mods;
        Directory.CreateDirectory(folder);
        var api = Release.For(ready[0].Profile)!.Api!;
        using (var source = api.Open())
        using (var file = File.Create(Path.Combine(folder, api.Name))) source.CopyTo(file);
        var wrongGame = Release.All.First(r => r.Game == "26.3").Mod;
        using (var source = wrongGame.Open())
        using (var file = File.Create(Path.Combine(folder, "renamed.jar"))) source.CopyTo(file);
        var wrong = Scanner.Scan(roots, only: ready[0].Profile).Plans.Single();
        check(wrong.HasMod && !wrong.CanLaunch && wrong.Removable != null && wrong.CanInstall, "wrong game build launch");
        // A launcher profile and the bundled files are enough. No launcher executable or network needed.
        var packs = Folder("Existing packs");
        Json("Existing packs/Curse", "minecraftinstance.json",
            new { gameVersion = "1.21.1", baseModLoader = new { name = "fabric-0.20.1" } });
        Json("Existing packs/AT", "instance.json", new { launcher = new { minecraftVersion = "1.21.1",
            loaderVersion = new { type = "Fabric", version = "0.20.1" } } });
        Json("Existing packs/Modrinth", "profile.json",
            new { metadata = new { game_version = "1.21.1", loader = "fabric", loader_version = "0.20.1" } });
        foreach (var app in new[] { "MultiMC", "PrismLauncher" })
        {
            string instance = $"Existing packs/{app}/instances/Example";
            Json(instance, "mmc-pack.json", new { components = new[] { new { uid = "net.minecraft", version = "1.21.1" },
                new { uid = "net.fabricmc.fabric-loader", version = "0.20.1" } } });
            Folder(instance + "/minecraft");
        }
        Json("Existing packs/.minecraft/versions/fabric", "fabric.json", new { id = "fabric", inheritsFrom = "1.21.1",
            libraries = new[] { new { name = "net.fabricmc:fabric-loader:0.20.1" } } });
        var plans = Scanner.Scan([packs]).Plans;
        check(plans.Count == 6 && plans.Select(p => p.Profile.Launcher).Distinct().Count() == 6, "launcher coverage");
        foreach (var plan in plans)
        {
            check(plan.IsNewInstall && plan.Files.Length == 2, $"missing Fabric API for {plan.Profile.Launcher}");
            Installer.Install(plan, [packs]);
            var installed = Scanner.Scan([packs], only: plan.Profile).Plans.Single();
            check(installed.CanLaunch && installed.State == State.Installed, $"installation failed on {plan.Profile.Launcher}");
        }
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { Scanner.FindLaunchers([drive], cancel.Token); throw new Exception("uncancellable drive search"); }
        catch (OperationCanceledException) { check(true, "drive cancellation"); }
    }
}
