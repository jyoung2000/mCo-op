using System.IO.Compression;
using MCoop;

internal static class IntegratedChecks
{
    public static void Run(string root, Action<bool, string> check, Action<Action, string> reject)
    {
        string home = Path.Combine(root, "MCo-op managed");
        var runtime = new IntegratedPrism(home);
        const string name = "Co-op (26.3) Friends";
        var folder = PrismInstances.Create(runtime.Library, name, PrismInstances.Bridge);
        var plan = Scanner.Scan([runtime.Instances]).Plans.Single();
        var p = plan.Profile;
        check(plan.CanLaunch && runtime.Owns(p), "new profile not owned");
        check(Scanner.Defaults().Contains(IntegratedPrism.Default.Instances), "missing library on restart");
        check(!runtime.Owns(p with { Folder = Path.Combine(home, "Library2", "instances", name, "minecraft") }), "prefix confusion");
        check(!runtime.Owns(p with { InstanceId = "../outside" }), "invalid ID accepted");
        reject(() => runtime.Play(p with { InstanceId = "Other" }), "other library accepted");
        reject(() => runtime.Edit(p with { SetupIssue = "Ambiguous" }), "ambiguous instance accepted");
        var request = runtime.Play(p);
        var start = request.Command;
        check(request.Direct && !start.UseShellExecute && start.ArgumentList.SequenceEqual(["-d", runtime.Library, "-l", name]),
            "play by ID with independent arguments");
        check(start.FileName.StartsWith(Path.Combine(home, "Runtime", "play-")) && File.Exists(start.FileName),
            "missing bundled runtime");
        check(start.WorkingDirectory == Path.GetDirectoryName(start.FileName) && !start.Environment.ContainsKey("MCOOP_EDITOR"),
            "play environment");
        string account = Path.Combine(runtime.Library, "accounts.json");
        File.WriteAllText(account, "unchanged");
        string save = Path.Combine(p.Folder, "saves", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(save)!);
        File.WriteAllText(save, "unchanged");
        string digest = Payload.Digest(start.FileName);
        var library = runtime.Play();
        check(!library.Direct && library.Command.FileName == start.FileName &&
            library.Command.ArgumentList.SequenceEqual(["-d", runtime.Library]), "library command");
        check(Directory.GetDirectories(Path.Combine(home, "Runtime")).Length == 1, "rewrote intact runtime");
        File.WriteAllText(start.FileName, "damaged");
        string extra = Path.Combine(start.WorkingDirectory, "unwanted.dll");
        File.WriteAllText(extra, "unrecognized");
        var repaired = runtime.Play(p);
        check(Payload.Digest(repaired.Command.FileName) == digest && !File.Exists(extra), "runtime not repaired safely");
        check(File.ReadAllText(account) == "unchanged" && File.ReadAllText(save) == "unchanged", "repair changed user data");
        check(Directory.GetDirectories(Path.Combine(home, "Runtime"), "*.old-*").Length == 1, "changed folder not preserved");
        if (typeof(IntegratedPrism).Assembly.GetManifestResourceNames().Contains("Editor.zip"))
        {
            var editor = runtime.Edit(p);
            var cmd = editor.Command;
            check(File.Exists(cmd.FileName) && cmd.FileName != start.FileName && !editor.Direct, "wrong editor executable");
            check(!cmd.UseShellExecute && cmd.ArgumentList.SequenceEqual(["-d", Path.Combine(home, "Editor"), "--show", name])
                && cmd.Environment["MCOOP_EDITOR"] == "1", "editor did not isolate accounts");
            Console.WriteLine("PASS integrated native editor resource, isolation and profile ID");
        }
        else reject(() => runtime.Edit(p), "missing editor silently opened a different binary");
        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, true))
            zip.CreateEntry("../escape.dll");
        archive.Position = 0;
        reject(() => runtime.Expand(archive, "play", null), "unsafe runtime path accepted");
        archive.Position = 0;
        reject(() => runtime.Expand(archive, "play", IntegratedPrism.PlayHash), "incorrect play hash accepted");
        check(!File.Exists(Path.Combine(home, "escape.dll")), "unsafe output");
        Directory.Move(folder, folder + "-moved");
        reject(() => runtime.Play(p), "moved instance launched");
        Console.WriteLine("PASS bundled official play runtime, cache recovery, account and world preservation");
    }
}
