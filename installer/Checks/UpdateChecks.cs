using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MCoop;

internal static class UpdateChecks
{
    // Build in-memory test archives. Nothing from the fixture feed is launched.
    private static byte[] Jar(string game, string version, string loader)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Add(string path, string text)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(text);
            }
            Add("META-INF/MANIFEST.MF", $"Implementation-Version: {version}\r\nBuilt-On-Minecraft: {game}\r\n");
            using var payload = Release.All.First(r => r.Game == "26.3").Mod.Open();
            using var original = new ZipArchive(payload, ZipArchiveMode.Read);
            foreach (var name in new[] { "dropin/core/ledger/Ledger.class", "dropin/mc/menu/CoopWorldsScreen.class",
                "dropin/mixin/mc/TitleScreenMixin.class", "dropin/mixin/mc/SelectWorldScreenMixin.class",
                "dropin/fabric/DropInFabric.class", "dropin/neoforge/DropInNeoForge.class", "dropin/mc/DropIn.class", "dropin.mixins.json" })
            {
                using var input = original.GetEntry(name)!.Open();
                using var output = zip.CreateEntry(name).Open();
                input.CopyTo(output);
            }
            Add("fabric.mod.json", JsonSerializer.Serialize(new { id = "dropin", version,
                entrypoints = new { main = new[] { "dropin.fabric.DropInFabric" } }, mixins = new[] { "dropin.mixins.json" } }));
            Add(loader, "modId = \"dropin\"\n[[mixins]]\nconfig = \"dropin.mixins.json\"");
        }
        return buffer.ToArray();
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        internal List<object> Releases { get; } = [];
        internal byte[] Bytes { get; set; } = [];
        internal int Downloads { get; private set; }
        internal void Publish(string tag, string name, bool draft = false, bool preview = true)
        {
            Releases.Add(new
            {
                tag_name = tag, draft, prerelease = preview,
                assets = new[] { new { name, state = "uploaded", size = Bytes.Length,
                    digest = "sha256:" + Convert.ToHexString(SHA256.HashData(Bytes)),
                    browser_download_url = "https://example.invalid/must-not-be-used" } }
            });
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var uri = request.RequestUri!;
            if (uri.Host == "api.github.com" && uri.AbsolutePath == "/repos/jyoung2000/mCo-op/releases")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(JsonSerializer.Serialize(Releases)) });
            if (uri.Host != "github.com" || !uri.AbsolutePath.StartsWith("/jyoung2000/mCo-op/releases/download/"))
                throw new Exception("Unexpected asset URL");
            Downloads++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) });
        }
    }

    internal static async Task Run(string root, Action<bool, string> check)
    {
        const string ver = "0.2.10";
        const string neo = "META-INF/neoforge.mods.toml";
        var api = new FakeGitHub { Bytes = Jar("26.3", ver, neo) };
        using var http = new HttpClient(api);
        var client = new GitHubUpdates(http);
        api.Publish("v0.2.9", "MCo-op-0.2.9.jar");
        api.Publish("v0.2.10", "MCo-op-0.2.10.jar");
        api.Publish("v0.5.0", "MCo-op-0.5.0.jar", draft: true);
        api.Publish("v0.8.0", "MCo-op-0.8.0+mc1.12.2.jar");
        api.Publish("v0.3.0-mc1.12.2-forge", "MCo-op-0.3.0+mc1.12.2-forge.jar");
        api.Publish("v0.3.1-mc1.12.2-cleanroom", "MCo-op-0.3.1+mc1.12.2.jar");
        api.Publish("v1.0.2-mc1.20.1", "MCo-op-1.0.2+mc1.20.1.jar");
        api.Publish("v0.0.1-mc1.21.1", "MCo-op-0.0.1+mc1.21.1.jar");
        api.Publish("installer-v3.0.0", "MCo-op-Installer.exe");
        api.Publish("installer-v1.2.3", "MCo-op-Installer.exe", preview: false);
        api.Publish("installer-v5.0.0", "foreign.exe", preview: false);
        var catalog = await client.CheckAsync();
        check(catalog.Installer?.Version.ToString() == "1.2.3", "installer version, asset and prerelease filters");
        check(catalog.Mods.Single(r => r.Game == "26.3").Version.ToString() == ver, "numeric version order, draft, wrong asset");
        check(catalog.Mods.Single(r => r.Game == "1.21.1").Version == Release.All.Single(r => r.Game == "1.21.1").Version, "older release selected");
        check(catalog.Mods.Single(r => r.Game == "1.20.1").Version.ToString() == "1.0.2", "Forge/Fabric line");
        check(catalog.Mods.Single(r => r.Loaders.ContainsKey("Cleanroom")).Version.ToString() == "0.3.1", "Cleanroom line");
        check(catalog.Mods.Single(r => r.Game == "1.12.2" && r.Loaders.ContainsKey("Forge")).Version.ToString() == "0.3.0", "Forge line");
        check(catalog.LatestInstaller?.ToString()=="1.2.3", "latest stable installer omitted");
        var stable=new FakeGitHub { Bytes=[1,2,3] };
        stable.Publish($"installer-v{GitHubUpdates.Current}", "MCo-op-Installer.exe",preview:false);
        using var stableClient=new HttpClient(stable);
        var same=await new GitHubUpdates(stableClient).CheckAsync();
        check(same.LatestInstaller==GitHubUpdates.Current &&
            (same.Installer!=null)==GitHubUpdates.DisplayVersion.Contains('-'), "stable release must supersede its own preview");
        check(!GitHubUpdates.IsUpgrade(new Version(0,0,1)), "installer downgrade");
        check(api.Downloads == 0, "automatic check downloaded a binary");

        var parent = Directory.CreateDirectory(Path.Combine(root, "updates")).FullName;
        var installed = Jar("26.3", "0.1.0", neo);
        string ProfileDir(string label, string? version, string game = "26.3")
        {
            var dir = Directory.CreateDirectory(Path.Combine(parent, label)).FullName;
            File.WriteAllText(Path.Combine(dir, "minecraftinstance.json"), JsonSerializer.Serialize(
                new { name = label, gameVersion = game, baseModLoader = new { name = "neoforge-26.3.0.103" } }));
            if (version != null)
            {
                Directory.CreateDirectory(Path.Combine(dir, "mods"));
                File.WriteAllBytes(Path.Combine(dir, "mods", "renamed.jar"), Jar(game, version, neo));
            }
            return dir;
        }
        string locked = ProfileDir("A", "0.1.0");
        ProfileDir("B", "0.1.0");
        ProfileDir("C", "0.1.0");
        ProfileDir("D", "7.0.0");
        ProfileDir("E", null);
        ProfileDir("F", null, "26.4-snapshot-2");
        var rows = Scanner.Scan([parent], catalog: catalog).Plans;
        var updates = InstallBatch.Targets(rows, true);
        var fresh = InstallBatch.Targets(rows, false);
        check(updates.Length == 3 && updates.All(u => u.Action == "Update"), "older jars should offer Update");
        check(fresh.Length == 1 && fresh[0].Profile.Name == "E", "new installations must exclude installed and incompatible");
        check(rows.Single(p => p.Profile.Name == "F").Incompatible, "unsupported version filter");
        check(rows.Single(p => p.Profile.Name == "D") is { HasMod: true, CanInstall: false }, "newer jar downgrade");

        var correct = api.Bytes;
        api.Bytes = (byte[])correct.Clone();
        api.Bytes[0] ^= 1;
        var failures = await InstallBatch.RunAsync(updates, [parent], catalog, client);
        check(failures.All(x => x.Error != null) && api.Downloads == 1, "hash failure and shared download");
        check(updates.All(x => File.Exists(x.Previous) && Payload.Digest(x.Previous!) == x.PreviousHash), "failure changed existing jar");
        api.Bytes = correct;
        var path = Path.Combine(locked, "mods", "renamed.jar");
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var batch = await InstallBatch.RunAsync(updates, [parent], catalog, client);
            check(batch.Count(x => x.Error != null) == 1 && batch.Count(x => x.Backup != null) == 2, "isolated per-folder failure");
            check(batch.Where(x => x.Backup != null).All(x => Payload.Digest(x.Backup!) == x.Before.PreviousHash), "batch backups");
            check(api.Downloads == 2, "repeated downloads");
        }
        check((await InstallBatch.RunAsync(fresh, [parent], catalog, client)).Single().After?.State == State.Installed, "new install uses update");
        check(Scanner.Scan([parent], catalog: catalog).Plans.Count(p => p.State == State.Installed) == 3, "updated rescan");
        check(InstallBatch.Targets(Scanner.Scan([parent]).Plans, true, true).Length == 1, "offline downgrade or custom inclusion");

        var data = Jar("1.21.1", ver, neo);
        api.Bytes = data;
        api.Releases.Clear();
        api.Publish("v0.2.10", "MCo-op-0.2.10.jar");
        var wrong = await client.CheckAsync();
        var bad = (await InstallBatch.RunAsync(InstallBatch.Targets(Scanner.Scan([parent], catalog: wrong).Plans, true),
            [parent], wrong, client)).Single();
        check(bad.Error != null && File.Exists(path), "wrong game archive accepted");
        string current = Path.Combine(parent, "app.bin"), stage = Path.Combine(parent, "new.bin");
        File.WriteAllBytes(current, installed);
        File.WriteAllBytes(stage, data);
        var update = new Payload("app.bin", "test", Payload.Digest(stage));
        try { GitHubUpdates.Swap(current, stage, update, _ => throw new IOException("launch failed")); }
        catch (IOException ex) when (ex.Message == "launch failed") { }
        check(File.ReadAllBytes(current).SequenceEqual(installed) && update.Matches(stage), "failed launch rollback");
        var backup = GitHubUpdates.Swap(current, stage, update, p => check(update.Matches(p), "unverified launch"));
        check(File.ReadAllBytes(backup).SequenceEqual(installed) && update.Matches(current), "self-update backup");
    }
}
