using System.IO.Compression;
using System.Text.Json;
using MCoop;

if (args is ["--check-releases"])
{
    var github = new GitHubUpdates();
    var feed = await github.CheckAsync();
    Console.WriteLine($"Installer {GitHubUpdates.Current}, offer {feed.Installer?.Version.ToString() ?? "none"}");
    foreach (var release in Release.All)
    {
        using var bundled = release.Mod.Open();
        var remote = release with { Mod = release.Mod with { DownloadSize = bundled.Length } };
        await github.DownloadModAsync(remote, CancellationToken.None);
        Console.WriteLine($"PASS GitHub asset, checksum and metadata for {release.Mod.Name}");
    }
    return;
}

if (args is ["--scan"])
{
    var start = System.Diagnostics.Stopwatch.StartNew();
    var scan = Scanner.Scan(Scanner.Defaults());
    foreach (var row in scan.Plans)
        Console.WriteLine($"{row.Profile.Launcher} {row.Profile.Game} {row.Profile.Loader} {row.State} {row.Detail}");
    Console.WriteLine($"{scan.Plans.Count} profiles, {scan.Plans.Count(p => p.CanLaunch)} installed, {scan.Notices.Count} notices, {start.ElapsedMilliseconds} ms");
    return;
}

int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

void Reject(Action operation, string message)
{
    try { operation(); }
    catch (Exception ex) when (ex is IOException or InvalidOperationException) { checks++; return; }
    throw new Exception(message);
}

static void Json(string file, object data) => File.WriteAllText(file, JsonSerializer.Serialize(data));
static string Dir(string path, string child) => Directory.CreateDirectory(Path.Combine(path, child)).FullName;
static void Jar(string path, string id, string version = "0.1.1")
{
    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
    using var output = new StreamWriter(zip.CreateEntry("fabric.mod.json").Open());
    output.Write(JsonSerializer.Serialize(new { id, version }));
}

var root = Dir(Path.GetTempPath(), "MCoop tests " + Guid.NewGuid().ToString("N"));
try
{
    var matrix = Dir(root, "matrix");
    var friend = new Profile("Prism", "Friends", Dir(root, "friends"), "26.3", "Fabric", "0.20.1");
    Check(FriendSettings.Read(friend) == "", "Private directory must default to off");
    await JavaPlayerChecks.Run(Check);
    var inviteTarget = new JavaPlayer(Guid.NewGuid(), "Player_1");
    var hint = FriendSettings.StageLaunch(friend, inviteTarget);
    using (var json = JsonDocument.Parse(File.ReadAllBytes(hint)))
    {
        var fields = json.RootElement;
        Check(fields.EnumerateObject().Count() == 3 && fields.GetProperty("name").GetString() == inviteTarget.Name
            && fields.GetProperty("id").GetGuid() == inviteTarget.Id
            && Math.Abs(fields.GetProperty("issued").GetInt64() - DateTimeOffset.UtcNow.ToUnixTimeSeconds()) < 10,
            "Friends launch passes only the selected identity and timestamp");
    }
    FriendSettings.StageLaunch(friend, null);
    using (var inbox = JsonDocument.Parse(File.ReadAllBytes(hint)))
        Check(inbox.RootElement.GetProperty("id").ValueKind == JsonValueKind.Null
            && inbox.RootElement.GetProperty("name").GetString() == "", "Inbox clears selection");
    File.Delete(hint);
    foreach (var url in new[] { "http://example.org", "https://user@example.org", "https://example.org/v1", "https://server/?secret", "" })
        Reject(() => FriendSettings.Save(friend, url), "Invalid friends origin accepted");
    Reject(() => FriendSettings.Save(friend with { Game = "1.21.1" }, "https://example.org"), "Unsupported profile");
    FriendSettings.Save(friend, "https://friends.example.org/");
    Reject(() => FriendSettings.StageLaunch(friend, inviteTarget), "Private directory overridden");
    Check(FriendSettings.Read(friend) == "https://friends.example.org", "Server origin");
    using (File.Create(Path.Combine(Dir(friend.Folder, "logs"), "latest.log")))
        Reject(() => FriendSettings.Save(friend, null), "Open game changed");
    FriendSettings.Save(friend, "http://127.0.0.1:8787");
    Check(FriendSettings.Read(friend) == "http://127.0.0.1:8787", "Loopback port");
    FriendSettings.Save(friend, null);
    Check(FriendSettings.Read(friend) == "" && Directory.GetFiles(friend.Folder, "*.bak", SearchOption.AllDirectories).Length == 2,
          "Opt out preserves old settings");
    var ids = new Dictionary<string, string> { ["Fabric"] = "net.fabricmc.fabric-loader", ["Forge"] = "net.minecraftforge",
        ["NeoForge"] = "net.neoforged", ["Cleanroom"] = "com.cleanroommc" };
    foreach (var r in Release.All)
    foreach (var (loader, version) in r.Loaders)
    {
        string dir = Dir(matrix, $"{r.Game}-{loader}");
        var uid = ids[loader];
        if (loader == "Cleanroom")
        {
            uid = "net.minecraftforge";
            Json(Path.Combine(Dir(dir, "patches"), "net.minecraftforge.json"), new { name = "Cleanroom", uid, version });
        }
        Json(Path.Combine(dir, "mmc-pack.json"), new { components = new[] {
            new { uid = "net.minecraft", version = r.Game }, new { uid, version } } });
        Dir(dir, loader == "Fabric" ? ".minecraft" : "minecraft");
    }
    var all = Scanner.Scan([matrix, matrix.ToUpperInvariant()]);
    Check(all.Plans.Count == 8 && all.Notices.Count == 0, "catalog or discovery mismatch");
    foreach (var row in all.Plans)
    {
        var p = row.Profile;
        var r = Release.For(p)!;
        Check(row.State == State.Ready && row.Files.Length == (p.Loader == "Fabric" ? 2 : 1), row.Detail);
        Check(!row.CanLaunch, "profile without MCo-op can launch");
        Check(Installer.Install(row, [matrix]) == null, "unwanted backup");
        Check(r.Mod.Matches(Path.Combine(p.Mods, r.Mod.Name)), "incorrect jar");
        if (p.Loader == "Fabric") Check(r.Api!.Matches(Path.Combine(p.Mods, r.Api.Name)), "missing API");
        var verified = Scanner.Scan([p.Mods]).Plans.Single();
        Check(verified.State == State.Installed, "mods path or recheck");
        Check(verified.CanLaunch && !verified.CanInstall, "installed profile must offer Launch only");
        Check(verified.Removable is {} active && active.Hash == Payload.Digest(active.Path), "missing removal target");
        Check(ClientLauncher.Recheck(verified, [matrix], UpdateCatalog.Bundled) == p, "launch recheck selected wrong profile");
        Reject(() => Installer.Install(row, [matrix]), "repeat install succeeded");
        Console.WriteLine($"PASS {p.Game} {p.Loader} {p.Version}");
    }
    Check(Scanner.Scan([matrix]).Plans.All(r => r.State == State.Installed), "installed state");
    BedrockChecks.Run(matrix, Check, Reject);

    var official = Dir(root, "launcher");
    var custom = Dir(root, "Game Ω");
    var versions = Dir(official, "versions");
    void VersionFile(string id, string game, string lib) =>
        Json(Path.Combine(Dir(versions, id), id + ".json"), new { id, inheritsFrom = game, libraries = new[] { new { name = lib } } });
    const string fabricId = "fabric-loader-0.20.1-1.21.1";
    VersionFile(fabricId, "1.21.1", "net.fabricmc:fabric-loader:0.20.1");
    VersionFile("1.20.1-forge-47.4.29", "1.20.1", "net.minecraftforge:forge:1.20.1-47.4.29");
    var profileFile = Path.Combine(official, "launcher_profiles.json");
    Json(profileFile, new { profiles = new { first = new { name = "Custom", lastVersionId = fabricId, gameDir = custom } } });
    var parsed = Scanner.Scan([versions]);
    Check(parsed.Plans.Count == 2 && parsed.Plans.All(r => r.State == State.Ready), "official discovery");
    var target = parsed.Plans.Single(r => r.Profile.Name == "Custom");
    Check(target.Profile.Folder == custom, "gameDir ignored");
    var mods = Dir(custom, "mods");
    var old = Path.Combine(mods, "renamed.jar");
    Jar(old + ".disabled", "dropin");
    Check(!Scanner.Scan([official]).Plans.Any(p => p.HasMod), "disabled jar counted");
    Jar(old, "dropin");
    var oldHash = Payload.Digest(old);
    Reject(() => Installer.Install(target, [official]), "race with external mod change");
    Plan Custom() => Scanner.Scan([official]).Plans.Single(r => r.Profile.Folder == custom);
    var change = Custom();
    Check(change.State == State.Different, "old jar not detected");
    Check(change.HasMod && !change.IsNewInstall && change.CanInstall, "different build missing from Installed");
    var backup = Installer.Install(change, [official]);
    Check(backup != null && Payload.Digest(backup) == oldHash && !File.Exists(old), "backup not retained");
    Check(Custom().State == State.Installed, "replacement failed");
    Check(Custom().HasMod && !Custom().CanInstall, "replacement should be installed and verified");
    Check(Scanner.Scan([official]).Plans.First().CanLaunch, "new install sorted above a launchable profile");
    var apiFile = Directory.GetFiles(mods, "fabric-api*.jar").Single();
    File.Delete(apiFile);
    Check(Custom().Action == "Add API", "missing API repair");
    Check(!Custom().CanLaunch, "cannot launch without Fabric API");
    Check(Custom().Removable?.Path == Path.Combine(mods, Release.For(target.Profile)!.Mod.Name), "repair profile cannot be removed");
    Check(Custom().HasMod && !Custom().IsNewInstall, "missing API hid the installed mod");
    var installed = Scanner.Scan([official, matrix]).Plans.Where(p => p.HasMod).ToArray();
    Check(installed.Length == all.Plans.Count + 1 && installed.Last().Profile.Folder == custom
        && installed.SkipLast(1).All(p => p.CanLaunch),
        "profile missing Fabric API sorted above launchable profiles in Installed");
    Jar(apiFile, "fabric-api", "0.92.6+1.20.1");
    Check(Custom().State == State.Blocked, "wrong API version");
    Check(Custom().HasMod && !Custom().CanInstall, "wrong API hid the mod or allowed a write");
    File.Delete(apiFile);
    Jar(apiFile, "fabric-api", "0.116.0+1.21.1");
    Check(Custom().State == State.Installed, "compatible existing API");
    Jar(old, "e4mc");
    Check(Custom().State == State.Blocked, "renamed e4mc");
    Check(!Custom().CanLaunch, "cannot launch with e4mc conflict");
    Check(Custom().HasMod && !Custom().CanInstall, "conflict hid the installed mod");
    File.Delete(old);
    Jar(old, "dropin");
    Check(Custom().State == State.Blocked, "duplicate detection");
    Reject(() => Installer.Remove(Custom(), [official]), "ambiguous jar removed");
    Check(Scanner.Scan([official]).Plans.Count(p => p.HasMod) == 1, "count profiles, not jar files");
    File.WriteAllText(old, "damaged");
    Check(Custom().State == State.Blocked, "damaged jar");
    File.Delete(old);
    var sameName = Path.Combine(mods, Release.For(target.Profile)!.Mod.Name);
    File.Delete(sameName);
    Reject(() => ClientLauncher.Recheck(change, [official], UpdateCatalog.Bundled), "stale launch after removal");
    Check(!Custom().HasMod && Custom().IsNewInstall, "backup counted after active jar removal");
    // A playable alternate build must actually contain the menu and the correct loader code.
    using (var source = Release.For(target.Profile)!.Mod.Open())
    using (var output = File.Create(sameName)) source.CopyTo(output);
    using (var alternate = ZipFile.Open(sameName, ZipArchiveMode.Update)) alternate.CreateEntry("custom-build.txt");
    Check(Custom().CanLaunch && Custom().State == State.Different, "Launch available for alternate build");
    Check(Scanner.Scan([official]).Plans.First().CanLaunch, "launchable alternate build should sort first");
    var sameNameHash = Payload.Digest(sameName);
    var replaced = Installer.Install(Custom(), [official]);
    Check(replaced != null && Payload.Digest(replaced) == sameNameHash, "same-name backup");
    Check(Custom() is { HasMod: true, State: State.Installed }, "same-name replacement not verified");
    File.Delete(profileFile);
    var shared = Scanner.Scan([official]);
    Check(shared.Plans.Count == 2 && shared.Plans.All(r => r.State == State.Blocked), "shared mods directory");
    Reject(() => Installer.Install(target, [official]), "stale gameDir");
    Check(!Directory.Exists(Path.Combine(official, "mods")), "wrote to launcher root");
    var sharedJar = Path.Combine(Dir(official, "mods"), "shared.jar");
    Jar(sharedJar, "dropin");
    var sharedMods = Scanner.Scan([official]).Plans;
    Check(sharedMods.All(p => p.HasMod && p.Removable == null), "shared mods directory permits removal");
    Reject(() => Installer.Remove(sharedMods.First(), [official]), "removed a shared jar");
    Check(File.Exists(sharedJar), "shared jar disappeared");

    string curse = Dir(root, "curse");
    string config = Path.Combine(curse, "minecraftinstance.json");
    void Curse(string version, string loader) => Json(config, new { name = "Test", gameVersion = version, baseModLoader = new { name = loader } });
    Plan CursePlan() => Scanner.Scan([curse]).Plans.Single();
    Curse("1.20.1", "forge-47.4.28");
    Check(CursePlan().State == State.Blocked, "early Forge");
    Curse("1.21.1", "neoforge-21.1.199");
    Check(CursePlan().State == State.Blocked, "early NeoForge");
    Curse("26.3", "fabric-0.19.1");
    Check(CursePlan().State == State.Blocked, "early Fabric");
    Curse("1.20.1", "fabric-0.20.1");
    Check(CursePlan().State == State.Ready && CursePlan().Files.Length == 2, "CurseForge Fabric with API");
    Curse("1.21.11", "fabric-0.20.1");
    Check(CursePlan().State == State.Blocked, "substring match");
    Curse("1.20.1", "forge-47.4.29");
    var ready = CursePlan();
    Check(ready.State == State.Ready, "CurseForge");
    Curse("1.12.2", "forge-14.23.5.2860");
    Reject(() => Installer.Install(ready, [curse]), "profile switched version");
    var legacy = Dir(Dir(curse, "mods"), "1.12.2");
    Jar(Path.Combine(legacy, "previous.jar"), "dropin");
    Check(CursePlan().State == State.Different, "legacy version-specific mods");
    var previous = Path.Combine(legacy, "previous.jar");
    var before = Payload.Digest(previous);
    using (File.Open(previous, FileMode.Open, FileAccess.Read, FileShare.Read))
        Reject(() => Installer.Install(CursePlan(), [curse]), "locked mod was replaced");
    Check(Payload.Digest(previous) == before && !Directory.EnumerateFiles(Path.Combine(curse, "mods")).Any(), "locked mod cleanup");
    var legacyPlan = CursePlan();
    using (File.Open(previous, FileMode.Open, FileAccess.Read, FileShare.Read))
        Reject(() => Installer.Remove(legacyPlan, [curse]), "removed a locked mod");
    Check(Payload.Digest(previous) == before, "locked jar was modified");
    var removed = Installer.Remove(legacyPlan, [curse]);
    Check(Payload.Digest(removed) == before && !File.Exists(previous) && CursePlan().IsNewInstall,
        "failed to back up the version-specific jar and restore Install");
    Reject(() => Installer.Remove(legacyPlan, [curse]), "second removal accepted");
    Jar(previous, "dropin", "0.0.9");
    Reject(() => Installer.Remove(legacyPlan, [curse]), "stale removal after jar changed");
    var changedPlan = CursePlan();
    Check(changedPlan.CanUpdate && changedPlan.Removable?.Path == previous, "missing update removal");
    Curse("1.20.1", "forge-47.4.29");
    Reject(() => Installer.Remove(changedPlan, [curse]), "stale removal after profile changed");
    Check(File.Exists(previous), "changed jar disappeared");
    var linkProfile = Dir(root, "linked");
    Json(Path.Combine(linkProfile, "minecraftinstance.json"), new { name = "Link", gameVersion = "1.20.1", baseModLoader = new { name = "forge-47.4.29" } });
    File.WriteAllText(Path.Combine(linkProfile, "mods"), "occupied");
    Check(Scanner.Scan([linkProfile]).Plans.Single().State == State.Blocked, "file at mods path");
    File.Delete(Path.Combine(linkProfile, "minecraftinstance.json"));
    File.WriteAllText(config, "{");
    var bad = Scanner.Scan([curse, matrix]);
    Check(bad.Notices.Count == 1 && bad.Plans.Count == 8, "malformed profile isolation");
    var saves = Dir(root, "saves");
    Json(Path.Combine(Dir(saves, "ignored"), "minecraftinstance.json"), new { gameVersion = "1.20.1" });
    Check(Scanner.Scan([root]).Plans.Count == 10, "included saves");
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    try { Scanner.Scan([root], cancel.Token); throw new Exception("cancellation ignored"); }
    catch (OperationCanceledException) { checks++; }
    await UpdateChecks.Run(root, Check);
    await RepairChecks.Run(root, Check);
    LaunchChecks.Run(root, Check);
    GameInstanceChecks.Run(Check);
    PrismChecks.Run(root, Check, Reject);
    IntegratedChecks.Run(root, Check, Reject);
    await PackChecks.Run(root, Check, Reject);
    await ImportChecks.Run(root, Check, Reject);
    await ContentChecks.Run(root, Check);
    DiscoveryChecks.Run(root, Check);
    TweakChecks.Run(root, Check, Reject);
    await GuestChecks.Run(friend, Dir(root,"guest-library"), Check);
    foreach (var row in Scanner.Scan([matrix]).Plans)
    {
        var jar = row.Removable!;
        string unrelated = Path.Combine(row.Profile.Mods, "other.jar");
        Jar(unrelated, "somethingelse");
        string settings = Path.Combine(Dir(row.Profile.Folder, "config"), "keep.txt");
        string world = Path.Combine(Dir(row.Profile.Folder, "saves"), "keep.txt");
        File.WriteAllText(settings, "config");
        File.WriteAllText(world, "world");
        var keep = Directory.EnumerateFiles(row.Profile.Mods).Where(f => f != jar.Path).ToDictionary(f => f, Payload.Digest);
        string copy = Installer.Remove(row, [matrix]);
        Check(Path.GetDirectoryName(copy) == Path.Combine(row.Profile.Folder, "MCo-op backups")
              && Payload.Digest(copy) == jar.Hash && !File.Exists(jar.Path), "wrong backup contents or location");
        Check(keep.All(kv => Payload.Digest(kv.Key) == kv.Value) && File.ReadAllText(settings) == "config"
              && File.ReadAllText(world) == "world", "removed a dependency, unrelated mod, config or world");
        var empty = Scanner.Scan([matrix], only: row.Profile).Plans.Single();
        Check(empty.IsNewInstall && !empty.CanLaunch && empty.Removable == null, "profile not ready after removal");
        Installer.Install(empty, [matrix]);
        Check(Scanner.Scan([matrix], only: row.Profile).Plans.Single().CanLaunch, "reinstall after removal");
    }
    Console.WriteLine($"PASS {checks} checks in disposable profiles");
}
finally
{
    var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
    if (StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(root), temp) &&
        Path.GetFileName(root).StartsWith("MCoop tests ", StringComparison.Ordinal)) Directory.Delete(root, true);
}
