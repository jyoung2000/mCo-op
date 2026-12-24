using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MCoop;

public static partial class Installer
{
    private const string HelperDir = "config/dropin/bedrock/";
    private const string Receipt = HelperDir + "mcoop-26.3.txt";

    public static bool SupportsBedrock(Profile p) => p.Game == "26.3" && p.Loader is "Fabric" or "NeoForge";
    public static bool BedrockManaged(Profile p) => File.Exists(Path.Combine(p.Folder, Receipt));

    public static void SetBedrock(Plan selected, IEnumerable<string> roots, bool enable, UpdateCatalog? catalog = null)
    {
        WithInstallerLock(() =>
        {
            var fresh = Scanner.Scan(roots, only: selected.Profile, catalog: catalog).Plans.SingleOrDefault();
            if (fresh == null || fresh.Removable == null || fresh.Removable != selected.Removable ||
                !SupportsBedrock(fresh.Profile) || (enable && fresh.State != State.Installed))
                throw new IOException("Install or update MCo-op in a separate Java 26.3 profile and rescan.");
            var p = fresh.Profile;
            RequireClosed(p);
            CheckDirectory(Path.Combine(p.Folder, HelperDir));
            if (BedrockManaged(p) == enable) throw new IOException("Bedrock LAN status changed. Rescan.");
            if (enable)
                foreach (string jar in Directory.EnumerateFiles(p.Mods, "*.jar"))
                    if (Identify(jar, null).Kind == Kind.Bridge)
                        throw new IOException($"Existing bridge mod {Path.GetFileName(jar)}. Use a clean test profile.");

            using var metadata = typeof(Payload).Assembly.GetManifestResourceStream("bedrock.json")!;
            var bundle = JsonSerializer.Deserialize<Payload>(metadata, JsonSerializerOptions.Web)!;
            using var stream = bundle.Open();
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(bundle.Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Damaged Bedrock tools. Download a fresh installer.");
            stream.Position = 0;
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            var loader = p.Loader == "Fabric" ? "Fabric" : "Neoforge";
            // Only fixed, installer-owned paths can be written or backed up. A receipt is never a path list.
            var files = new List<(string Target, ZipArchiveEntry? Entry, string Hash)>();
            void Add(string prefix, string relative)
            {
                string target = Path.Combine(p.Folder, relative);
                CheckDirectory(Path.GetDirectoryName(target)!);
                if (new FileInfo(target).LinkTarget != null || Directory.Exists(target))
                    throw new IOException($"Check the existing path {target}.");
                if (enable && File.Exists(target)) throw new IOException($"Keeping existing file {target}.");
                var entry = zip.GetEntry(prefix + "/" + relative) ?? throw new InvalidDataException(relative);
                using var input = entry.Open();
                files.Add((target, entry, Convert.ToHexString(SHA256.HashData(input))));
            }
            Add(p.Loader, $"mods/Geyser-{loader}-2.12.2-b1352.jar");
            Add(p.Loader, $"mods/Floodgate-{loader}-2.2.7-b69.jar");
            Add("Windows-discovery", HelperDir + "BedrockLanAdvertiser.exe");
            string config = $"config/Geyser-{p.Loader}/config.yml";
            if (enable)
            {
                string path = Path.Combine(p.Folder, config);
                CheckDirectory(Path.GetDirectoryName(path)!);
                if (new FileInfo(path).LinkTarget != null) throw new IOException("Check the linked Geyser configuration.");
                if (!File.Exists(path)) Add(p.Loader, config);
            }
            string receipt = Path.Combine(p.Folder, Receipt);
            if (new FileInfo(receipt).LinkTarget != null) throw new IOException("Check the linked Bedrock receipt.");
            var data = Encoding.UTF8.GetBytes($"{p.Loader} {bundle.Hash}\n");
            files.Add((receipt, null, Convert.ToHexString(SHA256.HashData(data))));

            var staged = new List<(string Temp, string Target, string Hash)>();
            var changed = new List<(string Target, string? Backup, string Hash)>();
            try
            {
                foreach (var (target, entry, hash) in files)
                {
                    if (!enable)
                    {
                        if (File.Exists(target) && Payload.Digest(target) != hash)
                            throw new IOException($"Keeping changed file {target}. Check it before disabling Bedrock LAN.");
                        continue;
                    }
                    var dir = Path.GetDirectoryName(target)!;
                    Directory.CreateDirectory(dir);
                    CheckDirectory(dir);
                    string temp = Path.Combine(dir, $".mcoop-{Guid.NewGuid():N}.tmp");
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        staged.Add((temp, target, hash));
                        if (entry == null) output.Write(data);
                        else { using var input = entry.Open(); input.CopyTo(output); }
                        output.Flush(true);
                    }
                    if (Payload.Digest(temp) != hash) throw new IOException($"Verification failed for {target}.");
                }
                RequireClosed(p);
                if (enable)
                    foreach (var (temp, target, hash) in staged)
                    {
                        CheckDirectory(Path.GetDirectoryName(target)!);
                        File.Move(temp, target);
                        changed.Add((target, null, hash));
                        if (Payload.Digest(target) != hash) throw new IOException($"Verification failed for {target}.");
                    }
                else
                    foreach (var (target, _, hash) in files)
                        if (File.Exists(target))
                            changed.Add((target, BackUp(p, new InstalledJar(target, hash)), hash));
            }
            catch (Exception failure)
            {
                try
                {
                    foreach (var (target, backup, hash) in changed.AsEnumerable().Reverse())
                    {
                        if (backup != null) File.Move(backup, target);
                        else if (Payload.Digest(target) == hash) File.Delete(target);
                    }
                }
                catch (Exception rollback) { throw new IOException($"Check {p.Folder} and MCo-op backups. {rollback.Message}", failure); }
                throw;
            }
            finally
            {
                foreach (var (temp, _, _) in staged)
                    try { File.Delete(temp); } catch (Exception e) when (Scanner.Recoverable(e)) { }
            }
            return true;
        });
    }
}
