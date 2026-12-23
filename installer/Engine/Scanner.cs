using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed record ScanResult(List<Plan> Plans, List<string> Notices);

public sealed class Scanner
{
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;
    private readonly HashSet<string> seen = new(Paths);
    private readonly List<Profile> found = [];
    private readonly List<string> notices = [];
    private readonly CancellationToken token;
    private static readonly HashSet<string> Skip = new(Paths)
    {
        "mods", "saves", "world", "logs", "assets", "libraries", "resourcepacks", "screenshots",
        "cache", "caches", "config", "versions", "runtime", "shaderpacks", "backups", "node_modules",
        ".git", "$Recycle.Bin", "System Volume Information", "Windows", "Program Files", "Program Files (x86)"
    };

    private Scanner(CancellationToken token) => this.token = token;

    public static IEnumerable<string> Defaults()
    {
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var dir in new[] { ".minecraft", "PrismLauncher/instances", "MultiMC/instances",
                     "ModrinthApp", "com.modrinth.theseus", "ATLauncher/instances",
                     "CurseForge/minecraft/Instances" })
            yield return Path.Combine(roaming, dir);
        yield return Path.Combine(local, "ModrinthApp");
        yield return Path.Combine(home, "curseforge/minecraft/Instances");
        yield return Path.Combine(home, "Documents/Curse/Minecraft/Instances");
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        foreach (var parent in new[] { "", "Games" })
        foreach (var path in new[] { ".minecraft", "PrismLauncher/instances", "MultiMC/instances",
                     "ModrinthApp", "curseforge/minecraft/Instances", "ATLauncher/instances" })
            yield return Path.Combine(drive.Name, parent, path);
    }

    public static ScanResult Scan(IEnumerable<string> roots, CancellationToken token = default,
        IProgress<string>? progress = null, Profile? only = null, UpdateCatalog? catalog = null)
    {
        var scan = new Scanner(token);
        foreach (var value in roots)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(value)) continue;
            var root = Anchor(value);
            scan.Walk(root);
        }
        var targets = new List<(Profile Profile, bool Shared)>();
        foreach (var group in scan.found.Where(p => p.Game != "").GroupBy(p => p.Folder, Paths))
        {
            token.ThrowIfCancellationRequested();
            var profiles = group.DistinctBy(p => (p.Game, p.Loader, p.Version)).ToArray();
            var modded = profiles.Where(p => p.Loader != "Vanilla").ToArray();
            bool shared = modded.Select(p => (p.Game, p.Loader)).Distinct().Count() > 1;
            foreach (var p in profiles)
            {
                token.ThrowIfCancellationRequested();
                if (only == null || only == p) targets.Add((p, shared));
            }
        }
        var plans = new Plan[targets.Count];
        int complete = 0;
        Parallel.For(0, targets.Count, new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = token }, i =>
        {
            var (p, shared) = targets[i];
            plans[i] = Installer.Inspect(p, shared, token, catalog);
            progress?.Report($"Checked {Interlocked.Increment(ref complete)} of {targets.Count} profiles");
        });
        return new(plans.OrderByDescending(p => p.CanLaunch)
            .ThenBy(p => p.State).ThenBy(p => p.Profile.Name, Paths).ToList(), scan.notices);
    }

    // Accept a launcher, an instance, a game directory, mods, or a version subdirectory.
    private static string Anchor(string value)
    {
        var start = new DirectoryInfo(Path.GetFullPath(value));
        if (Paths.Equals(start.Name, "mods") && start.Parent != null) start = start.Parent;
        if (Paths.Equals(start.Parent?.Name, "versions")) start = start.Parent!;
        if (Paths.Equals(start.Name, "versions") && start.Parent != null) start = start.Parent;
        if (start.Parent is {} parent && (File.Exists(Path.Combine(parent.FullName, "mmc-pack.json")) ||
            File.Exists(Path.Combine(parent.FullName, "instance.json")))) start = parent;
        if (Paths.Equals(start.Parent?.Name, "profiles") && start.Parent?.Parent is {} app &&
            File.Exists(Path.Combine(app.FullName, "app.db"))) return app.FullName;
        if (Paths.Equals(start.Name, "profiles") && start.Parent is {} root &&
            File.Exists(Path.Combine(root.FullName, "app.db"))) return root.FullName;
        return Path.TrimEndingDirectorySeparator(start.FullName);
    }

    private void Walk(string root)
    {
        var queue = new Queue<(string Folder, int Depth)>();
        queue.Enqueue((root, 0));
        int budget = 12000;
        while (queue.TryDequeue(out var item))
        {
            token.ThrowIfCancellationRequested();
            var (dir, depth) = item;
            if (!seen.Add(dir)) continue;
            try
            {
                if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) continue;
                if (File.Exists(Path.Combine(dir, "mmc-pack.json"))) { Prism(dir); continue; }
                if (File.Exists(Path.Combine(dir, "minecraftinstance.json"))) { Curse(dir); continue; }
                if (File.Exists(Path.Combine(dir, "app.db")) && Directory.Exists(Path.Combine(dir, "profiles")))
                {
                    found.AddRange(Modrinth.Read(dir));
                    continue;
                }
                if (File.Exists(Path.Combine(dir, "profile.json")) && LegacyModrinth(dir)) continue;
                if (File.Exists(Path.Combine(dir, "instance.json")) && ATLauncher(dir)) continue;
                if (Directory.Exists(Path.Combine(dir, "versions")) ||
                    File.Exists(Path.Combine(dir, "launcher_profiles.json")) ||
                    File.Exists(Path.Combine(dir, "launcher_profiles_microsoft_store.json"))) Official(dir);
                if (depth == 7) continue;
                foreach (var child in Directory.EnumerateDirectories(dir))
                {
                    token.ThrowIfCancellationRequested();
                    if (Skip.Contains(Path.GetFileName(child))) continue;
                    if (--budget < 0) { notices.Add($"Search limit reached at {root}. Add a narrower folder."); return; }
                    queue.Enqueue((child, depth + 1));
                }
            }
            catch (Exception ex) when (Recoverable(ex))
            {
                if (notices.Count < 100) notices.Add($"{dir} — {ex.Message}");
            }
        }
    }

    internal static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException or
        InvalidDataException or JsonException or ArgumentException or InvalidOperationException or NotSupportedException
        or DllNotFoundException or EntryPointNotFoundException or RegexMatchTimeoutException;

    private static JsonElement Read(string path)
    {
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (file.Length > 8_388_608) throw new InvalidDataException("Profile data is too large.");
        using var doc = JsonDocument.Parse(file, new JsonDocumentOptions { AllowTrailingCommas = true });
        return doc.RootElement.Clone();
    }

    private static JsonElement Field(JsonElement json, string key) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var v) ? v : default;
    private static string Text(JsonElement json, string key) =>
        Field(json, key) is { ValueKind: JsonValueKind.String } v ? v.GetString() ?? "" : "";
    private static string Or(string value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

    private void Prism(string dir)
    {
        var parts = Field(Read(Path.Combine(dir, "mmc-pack.json")), "components").EnumerateArray();
        string game = "", loader = "Vanilla", version = "";
        foreach (var part in parts)
        {
            var uid = Text(part, "uid");
            if (uid == "net.minecraft") game = Text(part, "version");
            var type = Profile.LoaderName(uid);
            if (type != "Vanilla" && loader != "Cleanroom") (loader, version) = (type, Text(part, "version"));
        }
        // Cleanroom's published MultiMC archive overrides the Forge component in a patch.
        var patch = Path.Combine(dir, "patches", "net.minecraftforge.json");
        if (game == "1.12.2" && loader == "Forge" && File.Exists(patch))
        {
            var mod = Read(patch);
            if (Text(mod, "name").Equals("Cleanroom", StringComparison.OrdinalIgnoreCase))
                (loader, version) = ("Cleanroom", Text(mod, "version"));
        }
        var cfg = Path.Combine(dir, "instance.cfg");
        var name = File.Exists(cfg) ? File.ReadLines(cfg).Take(400).FirstOrDefault(l => l.StartsWith("name="))?[5..] : null;
        var gameDirs = new[] { "minecraft", ".minecraft" }.Select(s => Path.Combine(dir, s)).Where(Directory.Exists).ToArray();
        if (gameDirs.Length != 1) throw new InvalidDataException("Launch this instance once and check its game directory.");
        var root = Directory.GetParent(dir)?.Parent;
        var launcher = root == null ? "Prism / MultiMC" :
            File.Exists(Path.Combine(root.FullName, "prismlauncher.cfg")) || Paths.Equals(root.Name, "PrismLauncher")
                ? "Prism Launcher" :
            File.Exists(Path.Combine(root.FullName, "multimc.cfg")) || Paths.Equals(root.Name, "MultiMC")
                ? "MultiMC" : "Prism / MultiMC";
        found.Add(new(launcher, Or(name ?? "", Path.GetFileName(dir)), gameDirs[0], game, loader,
            Profile.NormalizeVersion(version, game), Path.GetFileName(dir)));
    }

    private void Curse(string dir)
    {
        var data = Read(Path.Combine(dir, "minecraftinstance.json"));
        var mod = Field(data, "baseModLoader");
        var raw = Text(mod, "name");
        var game = Or(Text(data, "gameVersion"), Text(mod, "minecraftVersion"));
        var loader = Profile.LoaderName(raw.Split('-')[0]);
        found.Add(new("CurseForge", Or(Text(data, "name"), Path.GetFileName(dir)), dir, game, loader,
            Profile.NormalizeVersion(Or(raw, Text(mod, "forgeVersion")), game)));
    }

    private bool LegacyModrinth(string dir)
    {
        var data = Read(Path.Combine(dir, "profile.json"));
        var meta = Field(data, "metadata");
        if (Text(meta, "game_version") == "") return false;
        var ver = Field(meta, "loader_version");
        var game = Text(meta, "game_version");
        found.Add(new("Modrinth", Or(Text(meta, "name"), Path.GetFileName(dir)), dir, game,
            Profile.LoaderName(Text(meta, "loader")), Profile.NormalizeVersion(Or(Text(ver, "id"), Text(meta, "loader_version")), game)));
        return true;
    }

    private bool ATLauncher(string dir)
    {
        var data = Read(Path.Combine(dir, "instance.json"));
        var launcher = Field(data, "launcher");
        var game = Or(Text(launcher, "minecraftVersion"), Text(data, "inheritsFrom"));
        if (game == "" || launcher.ValueKind != JsonValueKind.Object) return false;
        var loader = Field(launcher, "loaderVersion");
        var type = Or(Text(loader, "type"), Text(launcher, "loaderType"));
        var version = Or(Text(loader, "version"), Text(launcher, "loaderVersion"));
        found.Add(new("ATLauncher", Or(Text(launcher, "name"), Path.GetFileName(dir)), dir, game,
            Profile.LoaderName(type), Profile.NormalizeVersion(version, game)));
        return true;
    }

    private void Official(string dir)
    {
        var versions = Path.Combine(dir, "versions");
        if (!Directory.Exists(versions)) return;
        var ids = new HashSet<string>(Paths);
        foreach (var config in new[] { "launcher_profiles.json", "launcher_profiles_microsoft_store.json" })
        {
            var path = Path.Combine(dir, config);
            if (!File.Exists(path)) continue;
            var profiles = Field(Read(path), "profiles");
            if (profiles.ValueKind != JsonValueKind.Object) continue;
            foreach (var entry in profiles.EnumerateObject())
            {
                var id = Text(entry.Value, "lastVersionId");
                if (id is "" or "." or ".." || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                ids.Add(id);
                var gameDir = Or(Text(entry.Value, "gameDir"), dir);
                if (!Path.IsPathFullyQualified(gameDir) || gameDir.StartsWith(@"\\") || !Directory.Exists(gameDir)) continue;
                ReadVersion(versions, id, Or(Text(entry.Value, "name"), id), gameDir);
            }
        }
        foreach (var folder in Directory.EnumerateDirectories(versions))
        {
            token.ThrowIfCancellationRequested();
            var id = Path.GetFileName(folder);
            if (!ids.Contains(id)) ReadVersion(versions, id, id, dir);
        }
    }

    private void ReadVersion(string versions, string id, string name, string dir)
    {
        var path = Path.Combine(versions, id, id + ".json");
        if (!File.Exists(path)) return;
        try
        {
            var data = Read(path);
            string game = Text(data, "inheritsFrom"), loader = "Vanilla", version = "";
            var libs = Field(data, "libraries");
            if (libs.ValueKind == JsonValueKind.Array)
            {
                foreach (var lib in libs.EnumerateArray())
                {
                    var fields = Text(lib, "name").Split(':');
                    if (fields.Length < 3) continue;
                    var kind = (fields[0] + ":" + fields[1]) switch
                    {
                        "net.fabricmc:fabric-loader" => "Fabric",
                        "net.minecraftforge:forge" or "net.minecraftforge:fmlloader" => "Forge",
                        "net.neoforged:neoforge" => "NeoForge",
                        "com.cleanroommc:cleanroom" => "Cleanroom",
                        "org.quiltmc:quilt-loader" => "Quilt",
                        _ => ""
                    };
                    if (kind != "" && loader != "Cleanroom") (loader, version) = (kind, fields[2]);
                }
            }
            var match = Regex.Match(id, @"^(?:(?<g>\d+(?:\.\d+){1,2})-)?(?<l>fabric-loader|forge|neoforge|cleanroom)-(?<v>\d+(?:\.\d+){1,3}(?:-alpha)?)(?:-(?<g>\d+(?:\.\d+){1,2}))?$", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                game = Or(game, match.Groups["g"].Value);
                if (loader == "Vanilla") (loader, version) = (Profile.LoaderName(match.Groups["l"].Value), match.Groups["v"].Value);
            }
            game = Or(game, Text(data, "id"));
            found.Add(new("Minecraft Launcher", name, Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)), game, loader,
                Profile.NormalizeVersion(version, game)));
        }
        catch (Exception ex) when (Recoverable(ex)) { notices.Add($"{id} — {ex.Message}"); }
    }
}
