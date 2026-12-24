using MCoop;

internal static class BedrockChecks
{
    internal static void Run(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        foreach (var plan in Scanner.Scan([root]).Plans)
        {
            var p = plan.Profile;
            var mods = Directory.GetFiles(p.Mods).ToDictionary(path => path, Payload.Digest);
            if (p.Game != "26.3")
            {
                reject(() => Installer.SetBedrock(plan, [root], true), "legacy profile was accepted");
                continue;
            }
            string config = Path.Combine(p.Folder, $"config/Geyser-{p.Loader}/config.yml");
            string helper = Path.Combine(p.Folder, "config/dropin/bedrock/BedrockLanAdvertiser.exe");
            void Enable() => Installer.SetBedrock(plan, [root], true);
            void Disable() => Installer.SetBedrock(plan, [root], false);
            check(!Installer.BedrockManaged(p) && !File.Exists(helper), "unexpected opt-in");
            if (p.Loader == "Fabric")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(config)!);
                File.WriteAllText(config, "keep");
            }
            var log = Path.Combine(Directory.CreateDirectory(Path.Combine(p.Folder, "logs")).FullName, "latest.log");
            using (File.Open(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
                reject(Enable, "open game accepted");
            Enable();
            check(File.ReadAllText(config).Contains(p.Loader == "Fabric" ? "keep" : "auth-type: floodgate"), "wrong Geyser config");
            check(Installer.BedrockManaged(p) && File.Exists(helper), "missing helper or receipt");
            check(Scanner.Scan([root], only: p).Plans.Single().State == State.Installed, "MCo-op lost after opt-in");
            reject(Enable, "double opt-in");
            reject(() => Installer.Remove(plan, [root]), "orphaned bridge");
            string geyser = Directory.GetFiles(p.Mods, "Geyser-*.jar").Single();
            string floodgate = Directory.GetFiles(p.Mods, "Floodgate-*.jar").Single();
            string renamed = Path.Combine(p.Mods, "other-bridge.jar");
            File.Copy(floodgate, renamed);
            File.Move(helper, helper + ".original");
            File.WriteAllText(helper, "changed");
            reject(Disable, "changed helper removed");
            check(File.Exists(geyser) && File.Exists(floodgate) && File.ReadAllText(helper) == "changed", "partial disable");
            File.Delete(helper);
            File.Move(helper + ".original", helper);
            using (File.Open(floodgate, FileMode.Open, FileAccess.Read, FileShare.Read))
                reject(Disable, "locked bridge removed");
            check(File.Exists(geyser) && File.Exists(floodgate) && Installer.BedrockManaged(p), "disable rollback");
            Disable();
            check(!Installer.BedrockManaged(p) && !File.Exists(geyser) && !File.Exists(floodgate) && !File.Exists(helper), "incomplete disable");
            check(File.Exists(config) && File.Exists(renamed) && mods.All(kv => Payload.Digest(kv.Key) == kv.Value), "unmanaged file changed");
            reject(Enable, "renamed bridge accepted");
            File.Delete(renamed);
            Directory.CreateDirectory(helper);
            reject(Enable, "blocked helper ignored");
            Directory.Delete(helper);
            check(!Directory.GetFiles(p.Mods, "*.tmp").Any() && !File.Exists(geyser), "partial enable");
            Console.WriteLine($"PASS {p.Loader} opt-in, config, conflicting mods, locks, rollback and removal");
        }
    }
}
