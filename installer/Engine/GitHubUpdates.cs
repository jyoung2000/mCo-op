using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed record InstallerUpdate(Version Version, Payload File);
public sealed record UpdateCatalog(IReadOnlyList<Release> Mods, InstallerUpdate? Installer)
{
    public Version? LatestInstaller { get; init; }
    public static UpdateCatalog Bundled { get; } = new(Release.All, null);
}

// Use only the public repository. Neither file names nor download URLs are taken on trust from a release.
public sealed class GitHubUpdates
{
    private const string Repository = "jyoung2000/mCo-op";
    private const string InstallerName = "MCo-op-Installer.exe";
    private static readonly HttpClient DefaultClient = new(new HttpClientHandler
        { UseCookies = false, AutomaticDecompression = DecompressionMethods.All })
        { Timeout = TimeSpan.FromMinutes(5) };
    private readonly HttpClient client;
    public static Version Current { get; } = new(typeof(GitHubUpdates).Assembly.GetName().Version!.ToString(3));

    public static string DisplayVersion { get; } = typeof(GitHubUpdates).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute),false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0]
        ?? Current.ToString();
    internal static bool IsUpgrade(Version stable) => stable > Current ||
        (stable==Current && DisplayVersion.StartsWith(Current+"-",StringComparison.Ordinal));

    public GitHubUpdates() : this(DefaultClient) { }
    internal GitHubUpdates(HttpClient client) => this.client = client;

    private static HttpRequestMessage Request(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd($"MCo-op-Installer/{Current}");
        return request;
    }

    public async Task<UpdateCatalog> CheckAsync(CancellationToken token = default)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(token);
        timer.CancelAfter(TimeSpan.FromSeconds(12));
        var releases = Release.All.ToArray();
        InstallerUpdate? installer = null;
        Version? latest = null;
        bool found = false;
        for (int page = 1; page <= 10; page++)
        {
            using var request = Request($"https://api.github.com/repos/{Repository}/releases?per_page=100&page={page}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timer.Token);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                throw new IOException("GitHub restricted the request. Try again later.");
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(8 * 1024 * 1024).WaitAsync(timer.Token);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(timer.Token));
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.GetProperty("draft").GetBoolean()) continue;
                var tag = item.GetProperty("tag_name").GetString() ?? "";
                var match = Regex.Match(tag, @"^(installer-)?v(\d{1,8}\.\d{1,8}\.\d{1,8})(-mc[\d.]+(?:-forge|-cleanroom)?)?\z");
                if (!match.Success || !Version.TryParse(match.Groups[2].Value, out var version)) continue;
                if (match.Groups[1].Success)
                {
                    if (match.Groups[3].Success || item.GetProperty("prerelease").GetBoolean()) continue;
                    if (Asset(item, tag, InstallerName, 256 * 1024 * 1024) is not {} file) continue;
                    found = true;
                    if (latest==null || version>latest) latest=version;
                    if (IsUpgrade(version) && (installer == null || version > installer.Version))
                        installer = new(version, file);
                    continue;
                }

                // Each supported loader family has a distinct release tag and artifact suffix.
                // The 26.3 line uses the original unqualified tag and jar.
                for (int i = 0; i < releases.Length; i++)
                {
                    var original = Release.All[i];
                    string old = original.Version.ToString();
                    string expected = original.Mod.Source.Replace(old, version.ToString(), StringComparison.Ordinal);
                    string name = original.Mod.Name.Replace(old, version.ToString(), StringComparison.Ordinal);
                    if (expected != tag || Asset(item, tag, name, 64 * 1024 * 1024) is not {} mod) continue;
                    found = true;
                    if (version > releases[i].Version) releases[i] = original with { Mod = mod };
                }
            }
            if (doc.RootElement.GetArrayLength() < 100) break;
            if (page == 10) throw new IOException("Incomplete GitHub release list.");
        }
        if (!found) throw new IOException("No matching GitHub releases found.");
        return new(releases, installer) { LatestInstaller=latest };
    }

    private static Payload? Asset(JsonElement release, string tag, string name, long maxSize)
    {
        foreach (var a in release.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != name || a.GetProperty("state").GetString() != "uploaded") continue;
            var digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
            long size = a.GetProperty("size").GetInt64();
            if (size <= 0 || size > maxSize || !Regex.IsMatch(digest ?? "", @"^sha256:[0-9a-fA-F]{64}\z"))
                throw new InvalidDataException($"No trustworthy size or SHA-256 for {name}.");
            return new(name, tag, digest![7..], size);
        }
        return null;
    }

    private async Task DownloadAsync(Payload file, Stream output, CancellationToken token)
    {
        var url = $"https://github.com/{Repository}/releases/download/{Uri.EscapeDataString(file.Source)}/{Uri.EscapeDataString(file.Name)}";
        using var request = Request(url);
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(token);
        timer.CancelAfter(TimeSpan.FromMinutes(5));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timer.Token);
        response.EnsureSuccessStatusCode();
        await using var input = await response.Content.ReadAsStreamAsync(timer.Token);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long count = 0;
        var buffer = new byte[81920];
        int length;
        while ((length = await input.ReadAsync(buffer, timer.Token)) != 0)
        {
            count += length;
            if (count > file.DownloadSize) throw new InvalidDataException("Download exceeds its published size.");
            hash.AppendData(buffer, 0, length);
            await output.WriteAsync(buffer.AsMemory(0, length), timer.Token);
        }
        if (count != file.DownloadSize ||
            !file.Hash.Equals(Convert.ToHexString(hash.GetHashAndReset()), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Download verification failed for {file.Name}.");
    }

    internal async Task<byte[]> DownloadModAsync(Release release, CancellationToken token)
    {
        using var data = new MemoryStream();
        await DownloadAsync(release.Mod, data, token);
        data.Position = 0;
        using var jar = new ZipArchive(data, ZipArchiveMode.Read);
        var manifest = Installer.Metadata(jar.GetEntry("META-INF/MANIFEST.MF")
            ?? throw new InvalidDataException("No MCo-op manifest."));
        string[] fields = manifest.Split('\n', StringSplitOptions.TrimEntries);
        string loader = release.Game == "1.12.2"
            ? release.Loaders.ContainsKey("Cleanroom") ? "dropin/cleanroom/DropInCleanroom.class" : "dropin/forge/DropInForge.class"
            : release.Loaders.ContainsKey("NeoForge") ? "META-INF/neoforge.mods.toml" : "META-INF/mods.toml";
        if (!fields.Contains($"Built-On-Minecraft: {release.Game}") ||
            !fields.Contains($"Implementation-Version: {release.Version}") ||
            jar.GetEntry("dropin/core/ledger/Ledger.class") == null || jar.GetEntry(loader) == null ||
            (release.Loaders.ContainsKey("Fabric") && jar.GetEntry("fabric.mod.json") == null))
            throw new InvalidDataException("The downloaded jar does not match this Minecraft version and loader.");
        foreach (var name in release.Loaders.Keys)
            if (ModIntegrity.Problem(jar, release.Game, name) is {} problem)
                throw new InvalidDataException(problem);
        return data.ToArray();
    }

    public async Task<string> UpdateInstallerAsync(InstallerUpdate update, string[] arguments, CancellationToken token)
    {
        string current = Environment.ProcessPath ?? throw new IOException("Could not locate the running installer.");
        if (!current.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            FileVersionInfo.GetVersionInfo(current).ProductName != "MCo-op Installer" || !IsUpgrade(update.Version))
            throw new IOException("Use the standalone Windows installer to update.");
        string stage = Path.Combine(Path.GetDirectoryName(current)!, $".mcoop-{Guid.NewGuid():N}.exe");
        try
        {
            await using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await DownloadAsync(update.File, file, token);
            var info = FileVersionInfo.GetVersionInfo(stage);
            if (info.ProductName != "MCo-op Installer" || info.FileVersion != $"{update.Version}.0" ||
                !update.File.Matches(stage)) throw new InvalidDataException("Unexpected installer version or checksum.");
            return Swap(current, stage, update.File, path =>
            {
                var start = new ProcessStartInfo(path) { UseShellExecute = false };
                foreach (var arg in arguments) start.ArgumentList.Add(arg);
                using var next = Process.Start(start) ?? throw new IOException("Could not open the updated installer.");
                if (!next.WaitForInputIdle(30000) || next.HasExited)
                    throw new IOException("The updated installer could not start.");
            });
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }

    // Windows permits a running executable to be renamed on the same volume. Leave the old
    // copy available for recovery. Do not launch anything if the rename or verification fails.
    internal static string Swap(string current, string stage, Payload update, Action<string> launch)
    {
        string backup = $"{current}.{Current}-{Guid.NewGuid():N}.bak";
        File.Move(current, backup);
        bool moved = false;
        try
        {
            File.Move(stage, current);
            moved = true;
            if (!update.Matches(current)) throw new InvalidDataException("Installer checksum changed during update.");
            launch(current);
            return backup;
        }
        catch
        {
            if (moved) File.Move(current, stage);
            File.Move(backup, current);
            throw;
        }
    }
}
