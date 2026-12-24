using MCoop;
internal static class PrismChecks
{
    public static void Run(string root, Action<bool,string> check, Action<Action,string> reject)
    {
        var data = Path.Combine(root, "PrismLauncher");
        string Make(string name, InstanceType type) => PrismInstances.Create(data, name, type);
        reject(() => Make("../oops", PrismInstances.Clean), "accepted path traversal");
        reject(() => Make("test\nname=oops", PrismInstances.Clean), "accepted cfg injection");
        reject(() => Make("CON", PrismInstances.Clean), "accepted invalid Windows name");
        reject(() => Make("unsupported", PrismInstances.Bridge with { Game = "26.4.1" }), "unverified Bedrock version");
        foreach (var type in PrismInstances.Modded.Append(PrismInstances.Bridge).Append(PrismInstances.Vanilla))
        {
            string name = $"Test {type.Game} {type.Loader} {(type.Bedrock ? "Bridge" : "Clean")}";
            var dir = Make(name,type);
            var p = Scanner.Scan([dir]).Plans.Single();
            check(p.Profile.Name == name && p.Profile.Game == type.Game && p.Profile.Loader == type.Loader, "profile round trip");
            check(p.CanLaunch && ClientLauncher.Command(p.Profile, Path.Combine(data,"prismlauncher.exe")).Direct, "instance cannot launch");
            check(Installer.BedrockManaged(p.Profile) == type.Bedrock, "incorrect Bedrock setup");
            check(PrismInstances.Matches(p, $"test {type.Game} {type.Loader.ToLowerInvariant()}") &&
                !PrismInstances.Matches(p,"not-present-992233"), "search mismatch");
            if (type.Vanilla) check(!Directory.Exists(p.Profile.Mods) && !p.HasMod && !p.CanInstall, "vanilla modified");
            else check(Directory.GetFiles(p.Profile.Mods,"*.jar").Length == (type.Bedrock ? 3 : type.Loader == "Fabric" ? 2 : 1), "unexpected jar count");
            reject(() => Make(name,type), "overwritten instance");
        }
        check(!Directory.EnumerateDirectories(data,".mcoop-create-*").Any(), "staging left behind");
        Console.WriteLine("PASS search, new Prism profiles, duplicate rejection and clean Bedrock setup");
    }
}
