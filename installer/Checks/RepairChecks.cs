using System.IO.Compression;
using MCoop;

internal static class RepairChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        string[] roots = [Path.Combine(root, "matrix")];
        var github = new GitHubUpdates();
        Plan[] Targets() => InstallBatch.Repairs(Scanner.Scan(roots).Plans);
        Task<List<InstallOutcome>> Repair() => InstallBatch.RunAsync(Targets(), roots, UpdateCatalog.Bundled, github);
        var originals = Scanner.Scan(roots).Plans;
        check(originals.Count == 8 && Targets().Length == 0, "repair touched a healthy profile");
        foreach (var row in originals)
        {
            using var jar = ZipFile.Open(row.Removable!.Path, ZipArchiveMode.Update);
            var suffix = row.Profile.Loader == "Fabric" ? "/mc/menu/CoopWorldsScreen.class" : "/mixin/mc/TitleScreenMixin.class";
            foreach (var entry in jar.Entries.Where(e => e.FullName.EndsWith(suffix, StringComparison.Ordinal)).ToList())
                entry.Delete();
        }
        var targets = Targets();
        check(targets.Length == 8 && targets.All(p => !p.CanLaunch && p.NeedsRepair), "broken client offered Launch");
        check(InstallBatch.Targets(targets, update: true, includeOther: true).Length == 0, "repairs counted as updates");
        var outcomes = await Repair();
        check(outcomes.Count == 8 && outcomes.All(o => o.Error == null && o.After?.CanLaunch == true &&
            o.Backup != null && Payload.Digest(o.Backup) == o.Before.PreviousHash), "repair or backup failed");
        var fabric = originals.First(p => p.Profile.Game == "26.3" && p.Profile.Loader == "Fabric");
        var profile = fabric.Profile;
        var api = Release.For(profile)!.Api!;
        string apiPath = Path.Combine(profile.Mods, api.Name);
        File.Delete(apiPath);
        check(Targets().Single().Files.Single() == api, "missing API scheduled unnecessary mod replacement");
        var repaired = (await Repair()).Single();
        check(repaired.After?.CanLaunch == true && repaired.Backup == null && api.Matches(apiPath), "API repair failed");

        var mod = fabric.Removable!;
        using (var jar = ZipFile.Open(mod.Path, ZipArchiveMode.Update))
        {
            jar.GetEntry("fabric.mod.json")!.Delete();
            using var writer = new StreamWriter(jar.CreateEntry("fabric.mod.json").Open());
            writer.Write("""{"id":"dropin","mixins":["dropin.mixins.json"]}""");
        }
        check(!Targets().Single().CanLaunch, "missing entry point passed");
        check((await Repair()).Single().After?.CanLaunch == true, "entry point repair failed");
        using (var jar = ZipFile.Open(mod.Path, ZipArchiveMode.Update)) jar.GetEntry("dropin.mixins.json")!.Delete();
        check(!Targets().Single().CanLaunch, "missing registration passed");
        var logs = Directory.CreateDirectory(Path.Combine(profile.Folder, "logs"));
        var log = Path.Combine(logs.FullName, "latest.log");
        var damaged = Payload.Digest(mod.Path);
        using (File.Open(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        {
            check(Installer.InUse(profile) && (await Repair()).Single().Error != null, "open game repaired");
            check(Payload.Digest(mod.Path) == damaged, "open game modified");
        }
        check((await Repair()).Single().After?.CanLaunch == true, "repair after close failed");
        File.WriteAllText(mod.Path, "broken");
        check((await Repair()).Single().After?.CanLaunch == true && Payload.Digest(mod.Path) == mod.Hash, "truncated jar repair");
        check(Targets().Length == 0, "repair not idempotent");

        const string ready = "[Render thread/INFO] MCo-op: Co-op Worlds button ready\n";
        File.WriteAllText(log, ready);
        var monitor = new LaunchWatch(profile);
        check(monitor.Poll() == LaunchState.Waiting, "stale success");
        File.AppendAllText(log, "[CHAT] " + ready);
        check(monitor.Poll() == LaunchState.Starting, "chat misread as success");
        File.AppendAllText(log, ready);
        check(monitor.Poll() == LaunchState.MenuReady, "fresh ready marker missed");
        var second = new LaunchWatch(profile);
        File.WriteAllText(log, "new session\n");
        check(second.Poll() == LaunchState.Starting, "log rotation missed");
        var reports = Directory.CreateDirectory(Path.Combine(profile.Folder, "crash-reports"));
        File.WriteAllText(Path.Combine(reports.FullName, "crash-test-client.txt"), "fixture");
        check(second.Poll() == LaunchState.Crashed, "crash not detected");
        Console.WriteLine("PASS eight menu repairs, backups, API, locked game, damaged archive, log rotation and launch monitor");
    }
}
