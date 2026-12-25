using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public static partial class Installer
{
    private enum Kind { Other, Coop, E4mc, Api, Mixin, Bridge }
    private static readonly StringComparer Paths = StringComparer.OrdinalIgnoreCase;

    internal static void CheckDirectory(string folder)
    {
        for (var dir = new DirectoryInfo(folder); dir != null; dir = dir.Parent)
        {
            if (dir.LinkTarget != null || (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                throw new IOException("Linked game or mods directory. Select its real location.");
        }
        if (File.Exists(folder)) throw new IOException("A file is blocking the mods directory.");
    }

    internal static string Metadata(ZipArchiveEntry entry)
    {
        if (entry.Length > 1_048_576) throw new InvalidDataException("Oversized mod metadata.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    // Read the top-level mod manifest only. Never load code or unpack a mod.
    private static (Kind Kind, string Version) Identify(string path, string? managedName)
    {
        string name = Path.GetFileName(path).ToLowerInvariant();
        ZipArchive archive;
        try { archive = ZipFile.OpenRead(path); }
        catch (InvalidDataException) when (name.Equals(managedName, StringComparison.OrdinalIgnoreCase))
        {
            // A truncated managed archive has no readable mod ID. Only recover the
            // exact catalog filename, retaining the original in MCo-op backups.
            return (Kind.Coop, "");
        }
        using var zip = archive;
        if (zip.GetEntry("dropin/core/ledger/Ledger.class") != null &&
            zip.GetEntry("META-INF/MANIFEST.MF") is {} manifest)
        {
            var version = Regex.Match(Metadata(manifest), @"(?m)^Implementation-Version: ([^\r\n]+)");
            if (version.Success) return (Kind.Coop, version.Groups[1].Value.Trim());
        }
        if (zip.GetEntry("fabric.mod.json") is {} fabric)
        {
            using var json = JsonDocument.Parse(Metadata(fabric), new JsonDocumentOptions
                { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = json.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("id", out var id))
            {
                var version = root.TryGetProperty("version", out var ver) ? ver.ToString() : "";
                switch (id.ToString())
                {
                    case "dropin": return (Kind.Coop, version);
                    case "e4mc" or "e4mc_minecraft": return (Kind.E4mc, version);
                    case "geyser-fabric" or "floodgate": return (Kind.Bridge, version);
                    case "fabric-api": return (Kind.Api, version);
                }
            }
        }
        if (zip.GetEntry("dropin/core/ledger/Ledger.class") != null) return (Kind.Coop, "");
        foreach (var file in new[] { "META-INF/neoforge.mods.toml", "META-INF/mods.toml", "mcmod.info" })
        {
            if (zip.GetEntry(file) is not {} entry) continue;
            var text = Metadata(entry);
            // Dependencies can mention dropin or e4mc. Only match a mod's own id.
            if (file.EndsWith(".toml"))
                text = Regex.Split(text, @"(?mi)^\s*\[\[dependencies\.")[0];
            var matches = Regex.Matches(text, """(?im)(?:^\s*modId\s*=|"modid"\s*:)\s*["']([^"']+)["']""");
            foreach (Match m in matches)
            {
                switch (m.Groups[1].Value.ToLowerInvariant())
                {
                    case "dropin": return (Kind.Coop, "");
                    case "e4mc" or "e4mc_minecraft": return (Kind.E4mc, "");
                    case "geyser_neoforge" or "floodgate": return (Kind.Bridge, "");
                    case "mixinbooter" or "unimixins": return (Kind.Mixin, "");
                }
            }
        }
        if (name.StartsWith("e4mc")) return (Kind.E4mc, "");
        if (Regex.IsMatch(name, @"^(?:mco-op|dropin)[-_.]")) throw new InvalidDataException("Unrecognized co-op jar.");
        if (name.Contains("mixinbooter") || name.Contains("unimixins")) return (Kind.Mixin, "");
        return (Kind.Other, "");
    }

    internal static Plan Inspect(Profile p, bool shared, CancellationToken token, UpdateCatalog? catalog = null)
    {
        var coop = new List<string>();
        InstalledJar? removable = null;
        Plan Block(string reason) => new(p, State.Blocked,
            coop.Count == 0 ? reason : $"MCo-op file found. {reason}", [], coop.Count != 0) { Removable = removable };
        if (p.SetupIssue != null) return Block(p.SetupIssue);
        var release = Release.For(p, catalog);
        Version? installedVersion = null;
        string? problem = null;
        if (release == null)
        {
            var loaders = Release.All.Where(r => r.Game == p.Game).SelectMany(r => r.Loaders)
                .Select(l => $"{l.Key} {l.Value}{(l.Key == "Cleanroom" ? "" : "+")}").ToArray();
            problem = loaders.Length > 0 ? $"Set up {string.Join(" or ", loaders)} for {p.Game} in your launcher, then rescan."
                : $"No MCo-op release for Minecraft {p.Game}.";
            if (p.Loader == "Vanilla")
            {
                if (PrismInstances.IsStandalone(p) && !shared)
                    return new Plan(p, State.Standalone, "Vanilla • No MCo-op or Bedrock bridge", [], false) { CanLaunch = true };
                return Block(problem);
            }
        }
        else if (shared) problem = "Different modded profiles share this folder. Set separate game directories.";
        else if (!release.Accepts(p))
            problem = $"Requires {p.Loader} {release.Loaders[p.Loader]}{(p.Loader == "Cleanroom" ? "" : "+")} for {p.Game}.";
        try
        {
            if (!Directory.Exists(p.Folder)) return Block("The game folder is missing. Scan again.");
            CheckDirectory(p.Mods);
            // Finish identifying jars even if an unrelated conflict prevents installation.
            bool api = false, mixin = false;
            var dirs = new List<string> { p.Mods };
            if (p.Game == "1.12.2") dirs.Add(Path.Combine(p.Mods, p.Game));
            foreach (var folder in dirs)
            {
                CheckDirectory(folder);
                if (!Directory.Exists(folder)) continue;
                foreach (var path in Directory.EnumerateFiles(folder, "*.jar"))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                        {
                            problem ??= $"Check linked mod {Path.GetFileName(path)} before installing.";
                            continue;
                        }
                        var (kind, version) = Identify(path, release?.Mod.Name);
                        switch (kind)
                        {
                            case Kind.Coop:
                                coop.Add(path);
                                if (Regex.IsMatch(version, @"^\d+\.\d+\.\d+\z"))
                                    Version.TryParse(version, out installedVersion);
                                break;
                            case Kind.E4mc:
                                problem ??= "Remove e4mc first. Its tunnel is included in MCo-op.";
                                break;
                            case Kind.Api when p.Loader == "Fabric":
                                if (api) problem ??= "Multiple Fabric API jars found. Keep just one.";
                                if (version.Contains('+') && version.Split('+')[1] != p.Game)
                                    problem ??= $"Check Fabric API {version}. Use a build for {p.Game}.";
                                api = true;
                                break;
                            case Kind.Mixin: mixin = true; break;
                        }
                    }
                    catch (Exception ex) when (Scanner.Recoverable(ex))
                    {
                        problem ??= $"Cannot verify {Path.GetFileName(path)}. Check this jar and rescan.";
                    }
                }
            }
            if (coop.Count > 1) return Block("Multiple MCo-op jars found. Keep just one.");
            if (coop.Count == 1 && !shared) removable = new(coop[0], Payload.Digest(coop[0]));
            if (problem != null || release == null) return Block(problem ?? "No compatible release.");
            bool addApi = p.Loader == "Fabric" && !api;
            var files = new List<Payload>();
            string? previous = null;
            string? issue = removable == null ? null : ModIntegrity.Problem(removable.Path, p);
            bool dependencyOnly = removable != null && addApi && issue == null;
            if (!dependencyOnly && (removable == null || !StringComparer.OrdinalIgnoreCase.Equals(release.Mod.Hash, removable.Hash)))
            {
                if (removable != null)
                {
                    // Game branches advance independently. A known 26.3 jar in a 1.20.1
                    // profile is repairable even when its version number is higher.
                    bool foreign = Release.All.Concat(catalog?.Mods ?? []).Any(r => r.Game != p.Game &&
                        StringComparer.OrdinalIgnoreCase.Equals(r.Mod.Hash, removable.Hash));
                    if (installedVersion > release.Version && !foreign)
                        return Block(issue ?? $"Keeping newer version {installedVersion}. Available here: {release.Version}.")
                            with { CanLaunch = !addApi && issue == null };
                    previous = removable.Path;
                }
                files.Add(release.Mod);
            }
            else if (issue != null) return Block(issue);
            if (addApi) files.Add(release.Api!);
            foreach (var file in files)
            {
                string target = Path.Combine(p.Mods, file.Name);
                if (!Paths.Equals(target, previous) && (Directory.Exists(target) || File.Exists(target)))
                    return Block($"Another file occupies {file.Name}.");
            }
            bool update = previous != null && installedVersion != null && installedVersion < release.Version;
            string detail = files.Count == 0 ? $"Verified MCo-op {release.Version}" :
                issue != null ? $"Repair needed. {issue}" :
                update ? $"Update {installedVersion} → {release.Version} • Backup included" :
                previous != null ? (addApi ? "Different build installed. Fabric API is missing." : "MCo-op installed • Different build") :
                addApi ? (files.Count == 1 ? "MCo-op installed. Fabric API is missing." : $"MCo-op {release.Version} • Includes Fabric API") :
                $"Ready to install MCo-op {release.Version}";
            if (mixin && p.Game == "1.12.2" && p.Loader == "Forge") detail += "  •  Possible Mixin conflict";
            return new(p, files.Count == 0 ? State.Installed : update ? State.Update : previous != null ? State.Different : State.Ready,
                detail, files.ToArray(), coop.Count != 0)
                { Removable = removable, SameVersionBuild = previous != null && installedVersion == release.Version,
                  NeedsRepair = issue != null || (removable != null && addApi),
                  CanLaunch = removable != null && !addApi && issue == null };
        }
        catch (Exception ex) when (Scanner.Recoverable(ex)) { return Block(ex.Message); }
    }

    public static string? Install(Plan selected, IEnumerable<string> roots, UpdateCatalog? catalog = null, byte[]? downloaded = null)
    {
        if (!selected.CanInstall) throw new InvalidOperationException("Select a compatible installation.");
        return WithInstallerLock(() =>
        {
            var fresh = Scanner.Scan(roots, only: selected.Profile, catalog: catalog).Plans.SingleOrDefault();
            if (fresh == null || fresh.State != selected.State || !fresh.Files.SequenceEqual(selected.Files) ||
                fresh.Removable != selected.Removable)
                throw new IOException("Profile or mods changed. Scan again before installing.");
            RequireClosed(fresh.Profile);
            return Commit(fresh, downloaded);
        });
    }

    public static string Remove(Plan selected, IEnumerable<string> roots, UpdateCatalog? catalog = null)
    {
        if (selected.Removable is not {} jar) throw new InvalidOperationException("No single MCo-op jar can be safely removed.");
        return WithInstallerLock(() =>
        {
            var fresh = Scanner.Scan(roots, only: selected.Profile, catalog: catalog).Plans.SingleOrDefault();
            if (fresh?.Removable != jar)
                throw new IOException("Profile or MCo-op jar changed. Rescan before removing.");
            RequireClosed(fresh.Profile);
            if (BedrockManaged(fresh.Profile)) throw new IOException("Disable Bedrock LAN before removing MCo-op.");
            return BackUp(fresh.Profile, jar);
        });
    }

    public static bool InUse(Profile profile)
    {
        foreach (var name in new[] { "latest.log", "debug.log" })
        {
            var path = Path.Combine(profile.Folder, "logs", name);
            if (!File.Exists(path)) continue;
            try { using var probe = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }
        return false;
    }

    public static void RequireClosed(Profile profile)
    {
        if (InUse(profile)) throw new IOException("Minecraft may be running. Close this profile before changing its files.");
    }

    internal static T WithInstallerLock<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, @"Local\MCoopInstaller");
        try
        {
            if (!mutex.WaitOne(0)) throw new IOException("Another installation is in progress.");
        }
        catch (AbandonedMutexException) { /* Ownership passed to this process. */ }
        try { return action(); }
        finally { mutex.ReleaseMutex(); }
    }

    private static string BackUp(Profile profile, InstalledJar jar)
    {
        var dir = Path.Combine(profile.Folder, "MCo-op backups");
        CheckDirectory(dir);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}-{Path.GetFileName(jar.Path)}.bak");
        CheckDirectory(Path.GetDirectoryName(jar.Path)!);
        if (File.GetAttributes(jar.Path).HasFlag(FileAttributes.ReparsePoint) || Payload.Digest(jar.Path) != jar.Hash)
            throw new IOException("Existing mod changed. Scan again.");
        // Check for readers before moving a mod, even on filesystems that allow renaming open files.
        using (File.Open(jar.Path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
        File.Move(jar.Path, path);
        return path;
    }

    private static string? Commit(Plan plan, byte[]? downloaded)
    {
        var p = plan.Profile;
        string? backup = null;
        var staged = new List<(Payload File, string Temp, string Target)>();
        var moved = new List<(Payload File, string Target)>();
        Directory.CreateDirectory(p.Mods);
        CheckDirectory(p.Mods);
        try
        {
            foreach (var file in plan.Files)
            {
                string temp = Path.Combine(p.Mods, $".mcoop-{Guid.NewGuid():N}.tmp");
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    staged.Add((file, temp, Path.Combine(p.Mods, file.Name)));
                    using var stream = file.DownloadSize == 0 ? file.Open() :
                        new MemoryStream(downloaded ?? throw new IOException("Missing update download."), writable: false);
                    stream.CopyTo(output);
                    output.Flush(true);
                }
                if (!file.Matches(temp)) throw new IOException($"Integrity check failed for {file.Name}.");
                if (file.Name.StartsWith("MCo-op-", StringComparison.OrdinalIgnoreCase)
                    && ModIntegrity.Problem(temp, p) is {} issue)
                    throw new InvalidDataException(issue);
            }
            RequireClosed(p);
            if (plan.Replacement is {} previous) backup = BackUp(p, previous);
            foreach (var (file, temp, target) in staged)
            {
                File.Move(temp, target);
                moved.Add((file, target));
                if (!file.Matches(target)) throw new IOException($"Verification failed for {file.Name}.");
            }
            return backup;
        }
        catch (Exception failure)
        {
            try
            {
                foreach (var (file, target) in moved)
                    if (file.Matches(target)) File.Delete(target);
                if (backup != null) File.Move(backup, plan.Previous!);
            }
            catch (Exception rollback)
            {
                throw new IOException($"{failure.Message} Check {p.Mods}. Recovery failed: {rollback.Message} {backup}", failure);
            }
            throw;
        }
        finally
        {
            foreach (var (_, temp, _) in staged)
                try { File.Delete(temp); } catch (Exception e) when (Scanner.Recoverable(e)) { }
        }
    }
}
