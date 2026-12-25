using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace MCoop;

// Accounts and downloads belong exclusively to the unmodified official portable build.
// The fork opens the same instances but uses an independent -d directory for its state.
public sealed class IntegratedPrism
{
    public static IntegratedPrism Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MCo-op"));
    internal const string PlayHash = "5bbcca31731ec5e267e8492899f51f983b4ee2ba79e220d1ba467c651073e593";
    private readonly string home;
    public string Library => Path.Combine(home, "Library");
    public string Instances => Path.Combine(Library, "instances");
    internal IntegratedPrism(string home)
    {
        if (!Path.IsPathFullyQualified(home)) throw new IOException("Could not find local application data.");
        this.home = Path.GetFullPath(home);
    }

    public bool Owns(Profile p)
    {
        if (p.InstanceId is not { Length: > 0 } id || id is "." or ".." ||
            id.IndexOfAny(['/', '\\', ':']) >= 0 || p.SetupIssue != null) return false;
        var folder = new DirectoryInfo(p.Folder);
        var parent = folder.Parent;
        return (folder.Name is "minecraft" or ".minecraft") && parent?.Name == id &&
            string.Equals(parent.Parent?.FullName, Instances, StringComparison.OrdinalIgnoreCase);
    }

    // A prior removal or replacement leaves a backup here. Respect that history,
    // including instances managed by older previews, even if the jar is now absent.
    public bool NeedsFirstInstall(Plan plan) => Owns(plan.Profile) &&
        InstallBatch.FirstInstallEligible(plan) &&
        !Installer.InUse(plan.Profile);

    public LaunchRequest Play(Profile? profile = null) => Prepare(profile, false);
    public LaunchRequest ImportCurse(PackBuild build)
    {
        if (build.Pack.Source!=PackCatalog.Curse || !uint.TryParse(build.Pack.Id,out uint project) || project==0 ||
            !build.Data.TryGetProperty("id",out var file) || !file.TryGetUInt32(out uint version) || version==0)
            throw new IOException("Choose a CurseForge file.");
        var request=Play();
        request.Command.ArgumentList.Add("--import");
        request.Command.ArgumentList.Add($"curseforge://install?addonId={project}&fileId={version}");
        return request;
    }

    public LaunchRequest Edit(Profile profile) => Prepare(profile, true);

    private LaunchRequest Prepare(Profile? profile, bool editor)
    {
        if (profile != null && !Owns(profile)) throw new IOException("Select an instance in the MCo-op library.");
        var data = editor ? Path.Combine(home, "Editor") : Library;
        Installer.CheckDirectory(data);
        Installer.CheckDirectory(Instances);
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(Instances);
        RuntimeTheme.Seed(data);
        if (profile != null)
        {
            Installer.CheckDirectory(profile.Folder);
            if (!File.Exists(Path.Combine(profile.Folder, "..", "mmc-pack.json")))
                throw new IOException("The selected instance has moved. Rescan your library.");
        }

        string resource = editor ? "Editor.zip" : "PrismPlay.zip";
        using var archive = typeof(IntegratedPrism).Assembly.GetManifestResourceStream(resource)
            ?? throw new IOException("This development build lacks " + resource + ". Use the complete Windows build.");
        var exe = Expand(archive, editor ? "editor" : "play", editor ? null : PlayHash);
        var start = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
        start.ArgumentList.Add("-d");
        start.ArgumentList.Add(data);
        if (profile != null)
        {
            start.ArgumentList.Add(editor ? "--show" : "-l");
            start.ArgumentList.Add(profile.InstanceId!);
        }
        start.Environment.Remove("QT_PLUGIN_PATH");
        start.Environment.Remove("QT_QPA_PLATFORM_PLUGIN_PATH");
        if (editor) start.Environment["MCOOP_EDITOR"] = "1";
        else start.Environment.Remove("MCOOP_EDITOR");
        return new(start, !editor && profile != null, editor ? "MCo-op Editor" : "Prism Launcher (included)");
    }

    // The executable and DLLs are always sourced from a resource inside this build.
    // Recheck every file against that immutable source, including Qt plugins and launch jars.
    internal string Expand(Stream archive, string kind, string? expected)
    {
        string hash = Convert.ToHexString(SHA256.HashData(archive));
        if (expected != null && !hash.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The bundled play runtime failed verification.");
        archive.Position = 0;
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        foreach (var entry in zip.Entries)
        {
            string key = entry.FullName.Replace('\\', '/');
            if (key.TrimEnd('/').Split('/').Any(part => part is "" or "." or ".." ||
                part.Contains(':') || part.EndsWith('.') || part.EndsWith(' ')) ||
                ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                throw new IOException("Unexpected runtime archive path.");
            if (key.EndsWith('/')) continue;
            if (!files.TryAdd(key, entry) || entry.Length > 128L * 1024 * 1024 ||
                (bytes += entry.Length) > 320L * 1024 * 1024 || files.Count > 1500)
                throw new IOException("Unexpected runtime archive contents.");
        }
        foreach (string required in new[] { "prismlauncher.exe", "platforms/qwindows.dll", "portable.txt", "jars/NewLaunch.jar" })
            if (!files.ContainsKey(required)) throw new IOException("Missing runtime file " + required);
        var common = Path.Combine(home, "Runtime");
        Installer.CheckDirectory(common);
        Directory.CreateDirectory(common);
        var dest = Path.Combine(common, kind + "-" + hash[..20]);
        var exe = Path.Combine(dest, "prismlauncher.exe");

        using var mutex = new Mutex(false, @"Local\MCoopRuntime-" + hash[..20]);
        try { if (!mutex.WaitOne(TimeSpan.FromSeconds(45))) throw new IOException("The launcher is still preparing. Try again."); }
        catch (AbandonedMutexException) { }
        try
        {
            Installer.CheckDirectory(dest);
            if (Directory.Exists(dest) && Identical(dest, files)) return exe;
            string stage = Path.Combine(common, ".prepare-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                foreach (var (key, entry) in files)
                {
                    var file = Path.Combine(stage, key);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    entry.ExtractToFile(file);
                }
                if (!Identical(stage, files)) throw new IOException("Could not verify extracted launcher files.");
                // Keep a changed runtime intact. Never repair or remove the library or any save.
                if (Directory.Exists(dest)) Directory.Move(dest, dest + ".old-" + Guid.NewGuid().ToString("N"));
                Directory.Move(stage, dest);
                return exe;
            }
            finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
        }
        finally { mutex.ReleaseMutex(); }
    }

    private static bool Identical(string root, Dictionary<string, ZipArchiveEntry> files)
    {
        int count = 0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var folder))
        {
            foreach (var item in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || item.LinkTarget != null) return false;
                if (item is DirectoryInfo) { pending.Push(item.FullName); continue; }
                var key = Path.GetRelativePath(root, item.FullName).Replace('\\', '/');
                if (!files.TryGetValue(key, out var entry) || ((FileInfo)item).Length != entry.Length) return false;
                using var source = entry.Open();
                using var actual = File.OpenRead(item.FullName);
                if (!SHA256.HashData(source).SequenceEqual(SHA256.HashData(actual))) return false;
                count++;
            }
        }
        return count == files.Count;
    }
}
