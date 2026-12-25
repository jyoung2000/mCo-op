using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MCoop;

internal static class ImportChecks
{
    private static byte[] Zip(params (string path,string text)[] files)
    {
        using var ms=new MemoryStream();
        using (var zip=new ZipArchive(ms,ZipArchiveMode.Create,true))
        {
            foreach (var (path,text) in files)
            {
                using var file=zip.CreateEntry(path).Open();
                file.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        return ms.ToArray();
    }

    private sealed class Mock : HttpMessageHandler
    {
        public bool Corrupt, Restricted, Escape;
        public int Downloads;
        private const string Base="/v1/modpacks/public/curseforge/77";
        private const string Url="https://www.curseforge.com/minecraft/modpacks/demo";
        private readonly byte[] pack=Zip(("manifest.json",
            """{"manifestType":"minecraftModpack","manifestVersion":1,"minecraft":{"version":"1.21.1","modLoaders":[{"id":"neoforge-21.1.268","primary":true}]},"files":[{"fileID":4,"projectID":5,"required":true}],"overrides":"overrides"}"""),
            ("overrides/config/demo.cfg","example"),("modlist.html","not imported"));
        private readonly byte[] resource=Zip(("pack.mcmeta","{}"));
        private byte[] Tech => Zip((Escape?"../escape.cfg":"config/demo.cfg","example"));
        private byte[] FileBody(byte[] b) { Downloads++; return Corrupt ? new byte[b.Length] : b; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var data=request.RequestUri!.AbsolutePath;
            object result=data switch
            {
                "/minecraft/modpacks/demo" => new { id=77 },
                "/v1/modpacks/public/modpack/search/20" => new { curseforge=new[]{77} },
                Base => new { id=77, type="modpack", status="success", name="Test CF", links=new[]{new{link=Url}},
                    versions=new[]{new{id=9,name="Release 1",targets=new[]{
                        new{name="minecraft",type="game",version="1.21.1"},new{name="neoforge",type="modloader",version="NeoForge"}}}} },
                Base+"/9" => new { id=9, parent=77, status="success", files=new object[]{
                    new {id=9,type="cf-extract", url="https://edge.forgecdn.net/pack",size=pack.Length,sha1=Convert.ToHexString(SHA1.HashData(pack))},
                    new {id=4,type="release",path="resourcepacks/",name="file.zip",url=Restricted?"":"https://edge.forgecdn.net/resource",
                        size=resource.Length,sha1=Convert.ToHexString(SHA1.HashData(resource))} } },
                "/pack" => FileBody(pack),
                "/resource" => FileBody(resource),
                "/search" => new { modpacks=new[]{new {slug="tekkit-2",name="Tekkit 2"}} },
                "/modpack/tekkit-2" => new { name="tekkit-2",displayName="Tekkit 2",minecraft="1.12.2",solder="https://solder.technicpack.net/api/" },
                "/api/modpack/tekkit-2" => new { name="tekkit-2",recommended="1.2.6",builds=new[]{"1.2.6","1.2.7"} },
                "/api/modpack/tekkit-2/1.2.6" => new { minecraft="1.12.2",mods=new object[]{
                    new {name="forge",version="14.23.5.2860"},new {name="settings",url="https://mirror-mods.technicpack.net/p.zip",
                        filesize=Tech.Length,md5=Convert.ToHexString(MD5.HashData(Tech))} } },
                "/p.zip" => FileBody(Tech),
                _ => throw new Exception($"Unexpected path {data}")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                Content=new ByteArrayContent(result as byte[] ?? JsonSerializer.SerializeToUtf8Bytes(result)) });
        }
    }

    public static async Task Run(string root,Action<bool,string> check,Action<Action,string> reject)
    {
        foreach (string invalid in new[] { "http://www.technicpack.net/modpack/tekkit-2","https://modrinth.com.example.com/modpack/demo",
            "https://modrinth.com/mod/demo","https://user@modrinth.com/modpack/demo","https://modrinth.com:8443/modpack/demo",
            "https://www.curseforge.com/minecraft/modpacks/demo/files/4x","https://api.technicpack.net/modpack/bad%2fpath",
            "curseforge://install?addonId=4&fileId=2&fileId=3", "https://localhost/test.zip" })
            reject(()=>PackCatalog.ParseLink(invalid),"accepted invalid link "+invalid);
        check(PackCatalog.ParseLink("https://modrinth.com/modpack/speed/version/1.2%2Bfabric").Version=="1.2+fabric","Modrinth pin");
        check(PackCatalog.ParseLink("https://cdn.modrinth.com/data/abc/versions/def/test.mrpack").Version=="def","MR archive");
        check(PackCatalog.ParseLink("https://www.feed-the-beast.com/modpacks/125-ftb-evolution?version=100684").Version=="100684","FTB pin");
        check(PackCatalog.ParseLink("https://api.technicpack.net/modpack/tekkit-smp").Id=="tekkit-smp","Technic API");
        check(PackCatalog.ParseLink("curseforge://install?addonId=77&fileId=9").Id=="77","CF scheme");
        var handler=new Mock();
        using var http=new HttpClient(handler);
        var c=new PackCatalog(http);
        var ct=CancellationToken.None;
        string lib=Path.Combine(root,"External","PrismLauncher");
        foreach (var tech in new[]{true,false})
        {
            string source=tech?PackCatalog.Technic:PackCatalog.Curse;
            var listing=(await c.Search(source,"demo",ct)).Single();
            var offered=await c.Versions(listing,ct);
            string link=tech?"https://www.technicpack.net/modpack/tekkit-2.1935271":"https://www.curseforge.com/minecraft/modpacks/demo/files/9";
            var project=(await c.Search(PackCatalog.MR,link,ct)).Single();
            var picked=(await c.Versions(project,ct)).First();
            check(project.Source==source && offered.First().Name==picked.Name,"catalog and link disagree");
            if (!tech)
            {
                var runtime=new IntegratedPrism(Path.Combine(root,"MCo-op managed"));
                check(runtime.ImportCurse(picked).Command.ArgumentList.TakeLast(2).SequenceEqual(["--import","curseforge://install?addonId=77&fileId=9"]),"wrong fallback");
            }
            var dir=await c.Install(picked,lib,source,null,ct);
            var plan=Scanner.Scan([dir]).Plans.Single();
            var p=plan.Profile;
            check(plan.CanLaunch && plan.HasMod && p.Version==(tech?"14.23.5.2860":"21.1.268"),"bad import");
            check(File.ReadAllText(Path.Combine(p.Folder,"config","demo.cfg"))=="example","missing config");
            if (!tech) check(File.Exists(Path.Combine(p.Folder,"resourcepacks","file.zip")) && !File.Exists(Path.Combine(p.Folder,"modlist.html")),"wrong CF files");
            int count=handler.Downloads;
            async Task ExpectFailure(string name)
            {
                try { await c.Install(picked,lib,name,null,ct); }
                catch(IOException) { return; }
                throw new Exception("unsafe install completed");
            }
            await ExpectFailure(source);
            check(handler.Downloads==count,"duplicate downloaded before validation");
            handler.Corrupt=true;
            await ExpectFailure("Bad");
            handler.Corrupt=false;
            handler.Restricted=handler.Escape=true;
            await ExpectFailure("Bad");
            handler.Restricted=handler.Escape=false;
            check(!Directory.Exists(Path.Combine(lib,"instances","Bad")),"failed import visible");
            File.Delete(plan.Removable!.Path);
            var eligible=Scanner.Scan([dir]).Plans.Single();
            check(InstallBatch.Automatic([eligible,eligible],true).Length==1 &&
                InstallBatch.Automatic([eligible],false).Length==0,"external setup or manual mode");
            string disabled=plan.Removable.Path+".disabled";
            File.WriteAllText(disabled,"disabled");
            check(InstallBatch.Automatic([eligible],true).Length==0,"reactivated disabled mod");
            File.Delete(disabled);
            Directory.CreateDirectory(Path.Combine(p.Folder,"logs"));
            using (File.Open(Path.Combine(p.Folder,"logs","latest.log"),FileMode.Create,FileAccess.ReadWrite,FileShare.None))
                check(InstallBatch.Automatic([eligible],true).Length==0,"modified active game");
            Installer.Install(eligible,[dir]);
            Installer.Remove(Scanner.Scan([dir]).Plans.Single(),[dir]);
            check(InstallBatch.Automatic(Scanner.Scan([dir]).Plans,true).Length==0,"undid removal");
        }
        Console.WriteLine("PASS link validation, Technic and CurseForge imports, checksums, fallback, external automation and exclusions");
    }
}
