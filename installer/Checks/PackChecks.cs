using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MCoop;

internal static class PackChecks
{
    private sealed class Provider : HttpMessageHandler
    {
        internal bool Corrupt,TechnicDown;
        internal int IndexCalls;
        private static readonly byte[] FileBytes = [1,2,3];
        private readonly byte[] archive;
        internal Provider()
        {
            using var output = new MemoryStream();
            using (var zip = new ZipArchive(output,ZipArchiveMode.Create,true))
            {
                void Write(string path,string data)
                {
                    using var entry = zip.CreateEntry(path).Open();
                    entry.Write(Encoding.UTF8.GetBytes(data));
                }
                var index = new
                {
                    game = "minecraft", formatVersion = 1,
                    dependencies = new Dictionary<string,string> { ["minecraft"]="1.21.1", ["fabric-loader"]="0.16.10" },
                    files = new object[] {
                        new { path = "config/test.txt", fileSize = FileBytes.Length, downloads = new[] { "https://cdn.modrinth.com/blob" },
                              hashes = new { sha512 = Convert.ToHexString(SHA512.HashData(FileBytes)) } },
                        new { path = "mods/server-only.jar", env = new { client = "unsupported" } }
                    }
                };
                Write("modrinth.index.json",JsonSerializer.Serialize(index));
                Write("overrides/config/priority.txt","common");
                Write("client-overrides/config/priority.txt","client");
                Write("server-overrides/config/other.txt","server");
            }
            archive = output.ToArray();
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var targets = new[] { new { name = "minecraft", version = "1.21.1", type = "game" },
                                  new { name = "neoforge", version = "21.1.222", type = "modloader" } };
            const string ftb = "/v1/modpacks/public/modpack";
            if(request.RequestUri!.AbsolutePath==ftb+"/search/20") Interlocked.Increment(ref IndexCalls);
            if(TechnicDown && request.RequestUri.AbsolutePath=="/search") throw new HttpRequestException("Offline");
            object data = request.RequestUri!.AbsolutePath switch
            {
                "/v2/search" => new { hits = new[] { new { project_id = "abc", title = "Demo" } } },
                "/v2/project/abc" => new { project_type = "modpack", id = "abc", title = "Demo" },
                "/v2/project/abc/version" => new[] { new { version_number = "r1", version_type = "release",
                    game_versions = new[] {"1.21.1", "1.13"}, loaders = new[] {"fabric","quilt"},
                    files = new[] { new { filename = "test.mrpack", url = "https://cdn.modrinth.com/pack",
                        size = archive.Length, hashes = new { sha512 = Convert.ToHexString(SHA512.HashData(archive)) } } } } },
                "/pack" => archive,
                "/blob" => Corrupt ? new byte[] { 1, 2, 4 } : FileBytes,
                ftb+"/search/20" => new { packs = new[] { 7 }, curseforge=new[]{7} },
                "/v1/modpacks/public/curseforge/7"=>new { status="success",type="modpack",id=7,name="Demo pack" },
                "/search"=>new { modpacks=new[]{new {slug="abc",name="Demo"},new {slug="abc",name="Demo"}} },
                ftb+"/7" => new { id = 7, status = "success", name = "Test pack", art = Array.Empty<object>(),
                                   versions = new[] { new { id = 42, name = "r2", targets } } },
                ftb+"/7/42" => new { id = 42, targets, files = new object[] {
                    new { path = "./config", name = "test.txt", url = "https://files.feed-the-beast.com/blob",
                        size = FileBytes.Length, hashes = new { sha256 = Convert.ToHexString(SHA256.HashData(FileBytes)) } },
                    new { serveronly = true, name = "server-only.jar" } } },
                _ => throw new Exception($"Unexpected request {request.RequestUri}")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new ByteArrayContent(data as byte[] ?? JsonSerializer.SerializeToUtf8Bytes(data)) });
        }
    }

    public static async Task Run(string root, Action<bool,string> check, Action<Action,string> reject)
    {
        var runtime = new IntegratedPrism(Path.Combine(root,"Pack tests"));
        var handler = new Provider();
        using var http = new HttpClient(handler);
        var catalog = new PackCatalog(http);
        var ct = CancellationToken.None;
        CatalogPage? page=null;
        await catalog.SearchAcross("Demo",p=>page=p,ct);
        check(page is {Items.Length:4,Pending.Length:0,Failed.Length:0} && page.Items.Select(p=>p.Source).Distinct().Count()==4 &&
            page.Items.Take(2).All(p=>p.Name=="Demo") && handler.IndexCalls==1,"All pack sources, exact matches, scoped IDs and one shared index");
        var before=handler.IndexCalls;
        await catalog.SearchAcross("Demo",p=>page=p,ct,includedSources:[PackCatalog.Technic,PackCatalog.MR]);
        check(page is {Items.Length:2} && handler.IndexCalls==before &&
            page.Items.All(p=>p.Source is PackCatalog.MR or PackCatalog.Technic),"Only checked sources receive the query");
        await catalog.SearchAcross("Demo",p=>page=p,ct,includedSources:[]);
        check(page is {Items.Length:0,Pending.Length:0} && handler.IndexCalls==before,"Empty source filter skips provider requests");
        await catalog.SearchAcross("Demo",p=>page=p,ct,includedSources:[PackCatalog.MR,PackCatalog.Ftb],
            compatible:async (pack,token)=>(await catalog.Versions(pack,token)).Any(b=>b.Game=="1.21.1" && b.Loader=="NeoForge"));
        check(page is {Items.Length:1} && page.Items[0].Source==PackCatalog.Ftb,"Filter by Minecraft and loader on the same release");
        using(var superseded=new CancellationTokenSource())
        {
            var final=false;
            try
            {
                await catalog.SearchAcross("Demo",p=>final|=p.Pending.Length==0,superseded.Token,
                    includedSources:[PackCatalog.MR],compatible:(_,_)=>{superseded.Cancel();return Task.FromResult(true);});
                throw new Exception("Superseded compatibility check completed");
            }
            catch(OperationCanceledException) { check(!final,"Cancelled compatibility checks cannot finalize stale results"); }
        }
        handler.TechnicDown=true;
        await catalog.SearchAcross("Demo",p=>page=p,ct);
        check(page is {Items.Length:3} && page.Failed.SequenceEqual([PackCatalog.Technic]),"One provider outage retains the other catalogs");
        handler.TechnicDown=false;
        int calls=handler.IndexCalls;
        await catalog.SearchAcross("https://modrinth.com/modpack/abc",p=>page=p,ct);
        check(page is {Items.Length:1} && page.Items[0].Source==PackCatalog.MR && handler.IndexCalls==calls,"Links bypass unrelated providers");
        try { await catalog.SearchAcross("Demo",_=>throw new Exception("Stale results"),new CancellationToken(true)); throw new Exception("Search ignored cancellation"); }
        catch(OperationCanceledException) { check(true,"Cancelled search cannot publish"); }
        foreach (var source in new[] { PackCatalog.MR, PackCatalog.Ftb })
        {
            var result = (await catalog.Search(source,"Demo",ct)).Single();
            var build = (await catalog.Versions(result,ct)).Single();
            var releasePin = new FriendPack(source,result.Id,build.Name,"1");
            var activity = new Activity(Guid.NewGuid(),"coop",result.Name,build.Loader,"session",false,
                "","","",releasePin,build.Game);
            var separate = await catalog.InstallFriendPack(activity,Path.Combine(root,"Friends " + source),new Progress<string>(),ct);
            check(File.Exists(Path.Combine(separate,"minecraft","config","test.txt")) &&
                File.Exists(Path.Combine(separate,"mcoop-pack.json")), "Standalone friend pack retains settings");
            foreach (var wrong in new[]{activity with { Game = "26.3" },activity with { Loader = "wrong" },
                activity with { Release = releasePin with { Version = "unpublished" } },
                activity with { Release = releasePin with { Project = "../invalid" } }})
            {
                try { await catalog.FriendBuild(wrong,ct); throw new Exception("Incorrect release selected"); }
                catch (IOException) { check(true,"Rejected unmatched friend pack"); }
            }
            var folder = await catalog.Install(build,runtime.Library,source,null,ct);
            var plan = Scanner.Scan([folder]).Plans.Single();
            var p = plan.Profile;
            var release = Release.For(p)!;
            check(plan.HasMod && plan.CanLaunch && runtime.Owns(p) && !runtime.NeedsFirstInstall(plan), "Unplayable " + source);
            check(File.ReadAllBytes(Path.Combine(p.Folder,"config","test.txt")).SequenceEqual(new byte[]{1,2,3}), "missing file");
            check(Directory.GetFiles(p.Mods).Length == (source == PackCatalog.MR ? 2 : 1), "mod count");
            check(release.Mod.Matches(Path.Combine(p.Mods,release.Mod.Name)), "wrong MCo-op jar");
            if (source == PackCatalog.MR)
            {
                check(File.ReadAllText(Path.Combine(p.Folder,"config","priority.txt")) == "client", "client override priority");
                check(!File.Exists(Path.Combine(p.Folder,"config","other.txt")), "server override");
                check(p.Version == release.Loaders["Fabric"] && release.Api!.Matches(Path.Combine(p.Mods,release.Api.Name)),
                    "Fabric minimum or API");
            }
            else
            {
                check(p.Version == "21.1.222", "downgraded pack loader");
                reject(() => PackCatalog.Pin(build, "20.1.1"), "accepted mismatched NeoForge");
            }
            handler.Corrupt = true;
            try
            {
                await catalog.Install(build,runtime.Library,"Broken",null,ct);
                throw new Exception("Accepted corrupted download");
            }
            catch (IOException ex) when (ex.Message.Contains("verification failed")) { handler.Corrupt = false; }
            check(!Directory.Exists(Path.Combine(runtime.Instances,"Broken")) &&
                !Directory.EnumerateDirectories(runtime.Library,".mcoop-create-*").Any(), "published incomplete instance");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                await catalog.Install(build,runtime.Library,"Cancelled",null,cancelled.Token);
                throw new Exception("Ignored cancellation");
            }
            catch (OperationCanceledException) { check(!Directory.Exists(Path.Combine(runtime.Instances,"Cancelled")), "published cancelled instance"); }

            // A fresh imported pack is eligible. Explicit removal with backup is respected.
            string jar = Path.Combine(p.Mods,release.Mod.Name);
            File.Delete(jar);
            var imported = Scanner.Scan([folder]).Plans.Single();
            check(runtime.NeedsFirstInstall(imported) && !IntegratedPrism.Default.NeedsFirstInstall(imported), "automatic setup scope");
            Installer.Install(imported,[folder]);
            Installer.Remove(Scanner.Scan([folder]).Plans.Single(),[folder]);
            check(!runtime.NeedsFirstInstall(Scanner.Scan([folder]).Plans.Single()), "removal undone");
        }
        var vanilla = PrismInstances.Create(runtime.Library,"Vanilla",PrismInstances.Vanilla);
        check(!runtime.NeedsFirstInstall(Scanner.Scan([vanilla]).Plans.Single()), "vanilla included");
        foreach (var path in new[] { "../escape", "C:/unsafe", @"config\..\bad", "bin/app.cmd", "con.txt", "mods/x.jar:hidden" })
            reject(() => PackCatalog.Relative(path), "unsafe path " + path);
        foreach (var url in new[] { "http://cdn.modrinth.com/blob", "https://localhost/", "https://cdn.modrinth.com.example.org" })
            reject(() => PackCatalog.Checked(url), "unsafe URL");
        Console.WriteLine("PASS Modrinth and FTB search, download verification, loader pins, automatic setup, removal and rollback");
    }
}
