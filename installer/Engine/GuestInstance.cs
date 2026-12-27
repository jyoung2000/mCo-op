using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public static class GuestInstance
{
    private sealed record Jar(string Path, long Size, string Sha512, string Sha1, string ModId, string Version, string Source);
    private static (string store, Jar[] files) Read(Profile profile, string hash)
    {
        if (!Regex.IsMatch(hash, @"\A[a-f0-9]{64}\z")) throw new IOException("Invalid mod list ID.");
        var dir = Path.Combine(profile.Folder,"config","dropin","modstore");
        Installer.CheckDirectory(dir);
        var file = new FileInfo(Path.Combine(dir,hash+".json"));
        if (!file.Exists || file.LinkTarget != null || file.Length > 4194304) throw new IOException("Missing mod list.");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(file.FullName));
        var jars = doc.RootElement.GetProperty("files").Deserialize<Jar[]>(JsonSerializerOptions.Web)
            ?? throw new IOException("Invalid mod list.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        var canonical = new StringBuilder("dropin-mods 1\n");
        foreach (var jar in jars.OrderBy(j => j.Path,StringComparer.Ordinal))
        {
            if (jar.Size is <= 0 or > 536870912 || (total += jar.Size) > 8589934592L || jars.Length > 1000
                || jar.Source != "peer" || !Regex.IsMatch(jar.Sha512, @"\A[a-f0-9]{128}\z")
                || !Regex.IsMatch(jar.Sha1, @"\A[a-f0-9]{40}\z")
                || !jar.Path.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)
                || jar.Path.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || jar.Path.Contains("..")
                || Regex.IsMatch(jar.Path, @"(?i)^(con|prn|aux|nul|com[0-9]|lpt[0-9])\.")
                || !names.Add(jar.Path) || jar.ModId.Any(char.IsControl) || jar.Version.Any(char.IsControl))
                throw new IOException("Unsafe mod list.");
            canonical.Append($"{jar.Path}\t{jar.Size}\t{jar.Sha512}\t{jar.Sha1}\t{jar.ModId}\t{jar.Version}\tpeer\t\t\n");
        }
        if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()))) != hash)
            throw new IOException("Mod list changed. Join again.");
        return (dir,jars);
    }

    public static string[] Review(Profile profile, string hash) => Read(profile,hash).files.Select(f => f.Path).ToArray();

    public static async Task<string> Create(Profile profile, Activity activity, string root, CancellationToken ct)
    {
        var (dir,files) = Read(profile, activity.Hash);
        var type = PrismInstances.Modded.Single(t => t.Game == "26.3" &&
            t.Loader.Equals(activity.Loader,StringComparison.OrdinalIgnoreCase));
        var name = "Friends " + activity.Hash[..10];
        for (int i=2;Directory.Exists(Path.Combine(root,"instances",name));i++) name = $"Friends {activity.Hash[..10]} ({i})";
        return await PrismInstances.CreateAsync(root,name,type,async (stage, token) => {
            string mods = Directory.CreateDirectory(Path.Combine(stage,"minecraft","mods")).FullName;
            foreach (var jar in files)
            {
                var source = new FileInfo(Path.Combine(dir,jar.Sha512+".jar"));
                if (!source.Exists || source.LinkTarget != null || source.Length != jar.Size)
                    throw new IOException("Missing verified file " + jar.Path);
                await using var input = source.OpenRead();
                await using var output = new FileStream(Path.Combine(mods,jar.Path), FileMode.CreateNew, FileAccess.ReadWrite);
                await input.CopyToAsync(output, token);
                output.Position = 0;
                if (Convert.ToHexStringLower(await SHA512.HashDataAsync(output,token)) != jar.Sha512)
                    throw new IOException("Checksum mismatch for " + jar.Path);
            }
        },ct);
    }
}
