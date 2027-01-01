using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MCoop;

internal static class ContentChecks
{
    private static byte[] Zip(params (string path,string text)[] entries)
    {
        using var bytes=new MemoryStream();
        using(var zip=new ZipArchive(bytes,ZipArchiveMode.Create,true))
        foreach(var (path,text) in entries)
        {
            using var s=zip.CreateEntry(path).Open();
            s.Write(Encoding.UTF8.GetBytes(text));
        }
        return bytes.ToArray();
    }
    private static byte[] Fabric(string id)=>Zip(("fabric.mod.json",JsonSerializer.Serialize(new { id,version="1.0.0" })));

    private sealed class Provider : HttpMessageHandler
    {
        internal readonly byte[] Mod=Fabric("sample"), Library=Fabric("samplelib");
        internal bool Corrupt;
        internal string Facets="";
        private static object Version(string id,string key,byte[] body,string loader="fabric",string game="1.21.1")=>new
        {
            id,project_id=key,game_versions=new[]{game},loaders=new[]{loader},version_type="release",version_number="1.0",
            files=new[]{new {primary=true,filename=key+(key=="sky"?".zip":".jar"),url="https://cdn.modrinth.com/"+key,size=body.Length,
                hashes=new { sha512=Convert.ToHexString(SHA512.HashData(body)) }}},
            dependencies=key=="a" ? new[]{new {project_id="b",version_id="pinned",dependency_type="required"},
                new {project_id="ignored",version_id="",dependency_type="optional"}} : []
        };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(request.RequestUri!.AbsolutePath=="/v2/search") Facets=Uri.UnescapeDataString(request.RequestUri.Query);
            object item=request.RequestUri!.AbsolutePath switch
            {
                "/v2/search"=>new {hits=new[]{new{project_id="a",project_type="mod",title="Example"}}},
                "/v2/project/b"=>new {id="b",icon_url="https://cdn.modrinth.com/data/a/icon.png"},
                "/v2/project/a"=>new {id="a",icon_url="https://cdn.modrinth.com/data/a/icon.png",gallery=new[]{
                    new {featured=false,url="https://cdn.modrinth.com/data/a/images/2.png"},
                    new {featured=true,url="https://cdn.modrinth.com/data/a/images/1.jpg"},
                    new {featured=false,url="https://example.org/data/a/images/fake.jpg"},
                    new {featured=false,url="https://cdn.modrinth.com/data/b/images/fake.jpg"}}},
                "/v2/project/sky/version"=>new[]{Version("sky1","sky",Library,"iris","1.21.1"),Version("sky2","sky",Library,"iris","26.3")},
                "/v2/project/a/version"=>new[]{Version("bad","a",Mod,"forge"),Version("old","a",Mod,"fabric","1.20.1"),Version("good","a",Mod)},
                "/v2/project/b/version"=>new[]{Version("wrong","b",Library),Version("pinned","b",Library)},
                "/a"=>Mod,
                "/b"=>Corrupt?new byte[Library.Length]:Library,
                "/public/curseforge/mods/search/popular"=>new {status="success",mods=new[]{new{id=5,name="Demo CF"}}},
                "/public/mod/5/versions/1.21.1/fabric"=>new {versions=new[]{new{id=87,name="other.jar",version="1",type="release",
                    url="https://edge.forgecdn.net/a",sha1=Convert.ToHexString(SHA1.HashData(Mod)),size=Mod.Length,
                    targets=new[]{new{type="game",name="minecraft",version="1.21.1"},new{type="modloader",name="fabric",version="Fabric"}}}}},
                _=>throw new Exception("Unexpected content request "+request.RequestUri)
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content=new ByteArrayContent(item as byte[]??JsonSerializer.SerializeToUtf8Bytes(item))});
        }
    }

    public static async Task Run(string root,Action<bool,string> check)
    {
        var parent=Path.Combine(root,"content","PrismLauncher");
        var type=PrismInstances.Modded.Single(t=>t.Game=="1.21.1" && t.Loader=="Fabric");
        Profile Make(string name,InstanceType preset) => Scanner.Scan([PrismInstances.Create(parent,name,preset)]).Plans.Single().Profile;
        var main=Make("Content main",type);
        var separate=Make("Content other",type);
        var vanilla=Make("Content vanilla",PrismInstances.Vanilla);
        string[] roots=[parent];
        var provider=new Provider();
        using var http=new HttpClient(provider);
        var catalog=new PackCatalog(http);
        var ct=CancellationToken.None;
        async Task Denied(Func<Task> action)
        {
            try { await action(); }
            catch (Exception e) when(e is IOException or InvalidDataException or OperationCanceledException)
                { check(true,"denied"); return; }
            throw new Exception("Unsafe content operation was accepted.");
        }
        const ContentKind dataKind=ContentKind.DataPack;
        string world=Directory.CreateDirectory(Path.Combine(main.Folder,"saves","Example")).FullName;
        File.WriteAllText(Path.Combine(world,"level.dat"),"original");
        string dataFile=Path.Combine(root,"Functions.zip");
        void WritePack(string meta)=>File.WriteAllBytes(dataFile,Zip(("pack.mcmeta","{\"pack\":"+meta+"}"),
            ("data/test/function/demo.mcfunction","say test")));
        check(PackCatalog.Worlds(main).SequenceEqual(["Example"]) && !PackCatalog.SupportsDataPacks(main with {Game="1.12.2"}),"World targets");
        WritePack("{\"pack_format\":15}");
        await Denied(()=>catalog.ImportContent(main,roots,dataKind,dataFile,ct,"Example"));
        WritePack("{\"pack_format\":48}");
        await Denied(()=>catalog.ImportContent(main,roots,dataKind,dataFile,ct));
        await Denied(()=>catalog.ImportContent(main,roots,dataKind,dataFile,ct,"../Example"));
        using(var busy=File.Open(Path.Combine(world,"session.lock"),FileMode.Create,FileAccess.ReadWrite,FileShare.None))
            await Denied(()=>catalog.ImportContent(main,roots,dataKind,dataFile,ct,"Example"));
        await catalog.ImportContent(main,roots,dataKind,dataFile,ct,"Example");
        check(PackCatalog.InstalledContent(main,dataKind,"Example").Contains("Functions.zip") &&
            File.Exists(Path.Combine(world,"datapacks","Functions.zip")) && !Directory.Exists(Path.Combine(main.Folder,"datapacks")) &&
            File.ReadAllText(Path.Combine(world,"level.dat"))=="original","World scoped datapacks");
        WritePack("{\"min_format\":[121,0],\"max_format\":121}");
        PackCatalog.InspectArchive(dataFile,main with {Game="26.3"},dataKind);
        await Denied(()=>Task.FromResult(PackCatalog.InspectArchive(dataFile,main with {Game="26.4.1"},dataKind)));
        WritePack("{\"min_format\":121,\"max_format\":129}");
        PackCatalog.InspectArchive(dataFile,main with {Game="26.4.1"},dataKind);
        check(PackCatalog.SearchPage(PackCatalog.Curse,dataKind,"test").Query.Contains("class=data-packs") &&
            PackCatalog.SearchPage(PackCatalog.Planet,dataKind,"test").AbsolutePath=="/data-packs/tag/test/","Web data pack searches");
        var mr=(await catalog.SearchContent(main,ContentKind.Mod,PackCatalog.MR,"Demo",ct)).Single();
        CatalogPage? combined=null;
        await catalog.SearchAcross("Demo",page=>combined=page,ct,main);
        check(combined is {Items.Length:2} && combined.Items.Any(x=>x.Source==PackCatalog.Curse)
            && combined.Items.Any(x=>x.Source==PackCatalog.MR),"Combined native mod search");
        await catalog.SearchAcross("Demo",p=>combined=p,ct,main,ContentKind.Mod,
            [main,main with {Game="26.3",Loader="NeoForge"}],[PackCatalog.MR]);
        check(combined is {Items.Length:1} && provider.Facets.Contains("versions:1.21.1") &&
            provider.Facets.Contains("versions:26.3") && provider.Facets.Contains("categories:fabric") &&
            provider.Facets.Contains("categories:neoforge"),"Multiple Minecraft and loader facets reach the chosen mod provider");
        check((await catalog.ProjectMedia("a",ct)).Icon.EndsWith("/a/icon.png"),"Client mod project icon");
        check((await catalog.ProjectMedia("b",ct)).Icon=="","Exclude unrelated project icon");
        var gallery=await catalog.Gallery(mr,ct);
        check(gallery.Count==2 && gallery[0].Small.EndsWith("/1.jpg"),"Featured screenshot first, external and unrelated images excluded");
        await Denied(()=>catalog.Gallery(mr,new CancellationToken(true)));
        var selected=(await catalog.ContentVersions(main,ContentKind.Mod,mr,ct)).Single();
        var preview=selected with {Data=System.Text.Json.JsonSerializer.SerializeToElement(new {version_type="beta"})};
        check(PackCatalog.ModAction(main,[preview]).Action=="Install beta","Label preview-only builds");
        check(PackCatalog.ModAction(main,[preview,selected]).File==selected,"Prefer stable build over beta");
        check(PackCatalog.ModAction(main,[]).Action=="Unavailable","Incompatible mods stay disabled");
        var sky=mr with { Id="sky" };
        var shaderRelease=(await catalog.ContentVersions(main,ContentKind.Shader,sky,ct)).Single();
        var match=await catalog.MatchingPack(main with { Game="26.3" },shaderRelease,ct);
        check(match.Id=="sky2" && match.Game=="26.3" && shaderRelease.Id=="sky1","Each game resolves its own compatible shader file");
        await Denied(()=>catalog.MatchingPack(main with { Game="1.20.1" },shaderRelease,ct));
        await Denied(()=>catalog.MatchingPack(main,selected,ct));
        var multi=PrismInstances.CreationPlan(parent,"Demo",[type,PrismInstances.Clean]);
        check(multi[0].Name=="Demo 1.21.1 Fabric" && multi[1].Name=="Demo 26.3 NeoForge","Batch names distinguish versions and loaders");
        check(PrismInstances.CreationPlan(parent,"Demo",[type]).Single().Name=="Demo","Single creation retains the requested name");
        await Denied(()=>Task.FromResult(PrismInstances.CreationPlan(parent,"Demo",[])));
        await Denied(()=>Task.FromResult(PrismInstances.CreationPlan(parent,"Demo",[type,type])));
        Directory.CreateDirectory(Path.Combine(parent,"instances",multi[1].Name));
        await Denied(()=>Task.FromResult(PrismInstances.CreationPlan(parent,"Demo",[type,PrismInstances.Clean])));
        check(!Directory.Exists(Path.Combine(parent,"instances",multi[0].Name)),"Batch collision rejected before creation");
        var batch=await catalog.WithDependencies(main,selected,ct);
        check(selected.Id=="good" && batch.Count==2 && batch.Last().Id=="pinned","wrong dependency, loader or Minecraft filter");
        provider.Corrupt=true;
        await Denied(()=>catalog.InstallContent(main,roots,batch,null,ct));
        check(!File.Exists(Path.Combine(main.Mods,"a.jar")),"partial install on dependency failure");
        provider.Corrupt=false;
        await Denied(()=>catalog.InstallContent(main,roots,batch,null,new CancellationToken(true)));
        await Denied(()=>catalog.InstallContent(main,roots,[selected with { Filename="../bad.jar" }],null,ct));
        await Denied(()=>catalog.InstallContent(main,roots,[selected with { Game="26.3" }],null,ct));
        await Denied(()=>catalog.InstallContent(main,roots,[selected with {Url="https://localhost/demo"}],null,ct));
        check((await catalog.InstallContent(main,roots,batch,null,ct)).Length==2,"dependency installation");
        check((await catalog.InstallContent(main,roots,batch,null,ct)).Length==0,"reinstalled identical file");
        check(PackCatalog.ModAction(main,[selected]).Action=="Disable","Detect active client mod");
        PackCatalog.ToggleMod(main,roots,selected,false,ct);
        check(PackCatalog.ModAction(main,[selected]).Action=="Enable" && File.Exists(Path.Combine(main.Mods,"b.jar")),
            "Disable preserves dependencies");
        await Denied(()=>catalog.InstallContent(main,roots,batch,null,ct));
        await Denied(()=>Task.Run(()=>PackCatalog.ToggleMod(main,roots,selected with { Hash=new string('0',128) },true,ct)));
        PackCatalog.ToggleMod(main,roots,selected,true,ct);
        check(PackCatalog.ModAction(main,[selected]).Action=="Disable","Re-enable verified original file");
        check(PackCatalog.InstalledContent(main,ContentKind.Mod).Contains("b.jar") &&
            !PackCatalog.InstalledContent(separate,ContentKind.Mod).Contains("b.jar"),"cross instance writes");
        var cf=(await catalog.SearchContent(separate,ContentKind.Mod,PackCatalog.Curse,"Demo",ct)).Single();
        var choice=(await catalog.ContentVersions(separate,ContentKind.Mod,cf,ct)).Single();
        check((await catalog.InstallContent(separate,roots,[choice],null,ct)).Single()=="other.jar","CurseForge file");
        await Denied(()=>catalog.InstallContent(main,roots,[choice],null,ct)); // identical mod ID in another file
        string Local(string file,byte[] bytes)
        {
            var path=Path.Combine(root,file);
            File.WriteAllBytes(path,bytes);
            return path;
        }
        var shader=Local("Sky.zip",Zip(("shaders/shadow.fsh","test")));
        var resource=Local("Grass.zip",Zip(("pack.mcmeta","{\"pack\":{}}"),("assets/demo/readme.txt","demo")));
        await catalog.ImportContent(main,roots,ContentKind.Shader,shader,ct);
        await catalog.ImportContent(vanilla,roots,ContentKind.ResourcePack,resource,ct);
        check(File.Exists(Path.Combine(main.Folder,"shaderpacks","Sky.zip")) &&
            File.Exists(Path.Combine(vanilla.Folder,"resourcepacks","Grass.zip")),"pack destinations");
        await Denied(()=>catalog.ImportContent(main,roots,ContentKind.ResourcePack,shader,ct));
        await Denied(()=>catalog.ImportContent(main,roots,ContentKind.Shader,resource,ct));
        await Denied(()=>catalog.ImportContent(main,roots,ContentKind.Shader,Local("escape.zip",Zip(("../escape",""),("shaders/file.fsh",""))),ct));
        await Denied(()=>catalog.ImportContent(vanilla,roots,ContentKind.Mod,Local("Vanilla.jar",Fabric("test")),ct));
        await Denied(()=>catalog.ImportContent(main,roots,ContentKind.Mod,Local("wrong.jar",Zip(("META-INF/mods.toml","modId='test'"))),ct));
        await Denied(()=>catalog.ImportContent(main,roots,ContentKind.Mod,Local("standalone.jar",Fabric("e4mc")),ct));
        var held=Path.Combine(Directory.CreateDirectory(Path.Combine(main.Folder,"logs")).FullName,"latest.log");
        using (File.Open(held,FileMode.Create,FileAccess.ReadWrite,FileShare.None))
            await Denied(()=>catalog.ImportContent(main,roots,ContentKind.ResourcePack,resource,ct));
        var old=File.ReadAllBytes(Path.Combine(main.Folder,"shaderpacks","Sky.zip"));
        await Denied(()=>catalog.ImportContent(main,roots,ContentKind.Shader,Local("Sky.zip",Zip(("shaders/x.fsh","different"))),ct));
        check(old.SequenceEqual(File.ReadAllBytes(Path.Combine(main.Folder,"shaderpacks","Sky.zip"))),"overwrite");
        check(!Directory.Exists(vanilla.Mods) && !Directory.EnumerateDirectories(main.Folder,".mcoop-content-*").Any() &&
            Scanner.Scan(roots,only:main).Plans.Single().CanLaunch,"unsafe files or changed MCo-op");
        check(PackCatalog.SearchPage(PackCatalog.Planet,ContentKind.Mod,"Furniture & More").AbsolutePath=="/mods/tag/furniture-more/" &&
              PackCatalog.SearchPage(PackCatalog.Planet,ContentKind.Shader,"").AbsolutePath=="/texture-packs/tag/shaders/","Planet Minecraft routing");
        Console.WriteLine("PASS per-instance mods, dependency pins, shaders, resource packs, imports, checksums, locks and rollback");
    }
}
