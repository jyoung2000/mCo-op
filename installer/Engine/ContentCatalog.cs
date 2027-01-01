using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public enum ContentKind { Mod, Shader, ResourcePack, DataPack }

public sealed record AddonRelease(Pack Project, ContentKind Kind, string Id, string Label, string Game,
    string Loader, string Filename, long Size, string Url, string Hash, JsonElement Data)
{
    public string Display => $"{Label}  •  {Size/1048576d:0.##} MB";
}

public sealed partial class PackCatalog
{
    public const string Planet="Planet Minecraft";
    private const string ModIndex="https://api.modpacks.ch/public";

    public static string DirectoryName(ContentKind kind) => kind switch
    {
        ContentKind.Mod=>"mods", ContentKind.Shader=>"shaderpacks", ContentKind.ResourcePack=>"resourcepacks",ContentKind.DataPack=>"datapacks",
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static string Loader(Profile p) => p.Loader=="Cleanroom" ? "forge" : p.Loader.ToLowerInvariant();
    private static string Escape(string value) => Uri.EscapeDataString(value);
    private static IEnumerable<JsonElement> ArrayOf(JsonElement data,string name) =>
        data.ValueKind==JsonValueKind.Object && data.TryGetProperty(name,out var list) && list.ValueKind==JsonValueKind.Array
            ? list.EnumerateArray() : [];
    public async Task<List<(string Full,string Small)>> Gallery(Pack pack,CancellationToken token)
    {
        return pack.Source==MR ? (await ProjectMedia(pack.Id,token)).Gallery : [];
    }

    public async Task<(string Icon,List<(string Full,string Small)> Gallery)> ProjectMedia(string id,CancellationToken token)
    {
        if(!TechKey(id)) return ("",[]);
        var data=await Json($"{ModrinthUrl}/project/{Escape(id)}",token);
        if(Text(data,"id")!=id) return ("",[]);
        string Image(string url,string folder="images/") => Uri.TryCreate(url,UriKind.Absolute,out var uri) &&
            uri.Scheme=="https" && uri.IsDefaultPort && uri.Host=="cdn.modrinth.com" && uri.UserInfo=="" &&
            uri.AbsolutePath.StartsWith($"/data/{id}/{folder}",StringComparison.Ordinal) ? url : "";
        var photos=ArrayOf(data,"gallery").Where(x=>x.ValueKind==JsonValueKind.Object)
            .OrderByDescending(x=>Text(x,"featured")=="True")
            .Select(x=>(Full:Image(Text(x,"raw_url")),Small:Image(Text(x,"url"))))
            .Where(x=>x.Full!="" || x.Small!="").Distinct().Take(24).ToList();
        return (Image(Text(data,"icon_url"),""),photos);
    }

    public async Task<byte[]> Screenshot(string url,CancellationToken token)
    {
        using var buffer=new MemoryStream();
        await Copy(url,buffer,8<<20,token);
        return buffer.ToArray();
    }

    private static bool Contains(JsonElement e,string key,string value) => ArrayOf(e,key).Any(x=>x.ToString()==value);
    private static string ProjectType(ContentKind kind) => kind.ToString().ToLowerInvariant();

    public static Uri SearchPage(string source,ContentKind kind,string term)
    {
        term=term.Trim();
        if (source==Planet)
        {
            var category=kind switch {ContentKind.Mod=>"mods",ContentKind.DataPack=>"data-packs",_=>"texture-packs"};
            var tag=Regex.Replace(term.ToLowerInvariant(),@"[^\p{L}\p{N}]+","-").Trim('-');
            if (kind==ContentKind.Shader && tag.Length==0) tag="shaders";
            return new($"https://www.planetminecraft.com/{category}/"+(tag==""?"":$"tag/{Escape(tag)}/"));
        }
        if (source==Curse)
        {
            var group=kind switch { ContentKind.Mod=>"mc-mods",ContentKind.Shader=>"shaders",ContentKind.DataPack=>"data-packs",_=>"texture-packs" };
            return new($"https://www.curseforge.com/minecraft/search?class={group}&page=1&pageSize=20&sortBy=relevancy&search={Escape(term)}");
        }
        if (source!=MR) throw new IOException("Unknown content provider.");
        return new($"https://modrinth.com/{ProjectType(kind)}s?q={Escape(term)}");
    }

    public async Task<List<Pack>> SearchContent(Profile profile,ContentKind kind,string source,string term,CancellationToken ct,Profile[]? loaders=null)
    {
        if (kind==ContentKind.Mod && profile.Loader=="Vanilla") return [];
        if(kind==ContentKind.DataPack && !SupportsDataPacks(profile)) return [];
        string q=Escape(term.Trim());
        if (source==MR)
        {
            var facets=new List<string[]> { new[] { "project_type:"+ProjectType(kind) }, (loaders??[profile]).Select(p=>"versions:"+p.Game).Distinct().ToArray() };
            if (kind==ContentKind.DataPack) facets.Add(["categories:datapack"]);
            if (kind==ContentKind.Mod) facets.Add((loaders??[profile]).Select(p=>"categories:"+Loader(p)).Distinct().ToArray());
            var data=await Json($"{ModrinthUrl}/search?query={q}&limit=40&facets={Escape(JsonSerializer.Serialize(facets))}",ct);
            // Modrinth v2 also returns multi-loader data pack projects as server-side mods.
            return ArrayOf(data,"hits").Where(x=>TechKey(Text(x,"project_id")) &&
                    (kind==ContentKind.DataPack ? Text(x,"project_type") is "datapack" or "mod" :
                    Text(x,"project_type")==ProjectType(kind) && Text(x,"client_side")!="unsupported"))
                .Select(x=>new Pack(MR,Text(x,"project_id"),Text(x,"title"),Text(x,"description"),Text(x,"icon_url"),
                    Number(x,"downloads"),default)).ToList();
        }
        if (source!=Curse || kind!=ContentKind.Mod) throw new IOException("Use the provider's search page for this category.");
        var endpoint=q.Length==0 ? "browse/popular" : "search/popular?term="+q;
        var response=await Json($"{ModIndex}/curseforge/mods/{endpoint}",ct);
        if (Text(response,"status")!="success") throw new IOException("CurseForge search is unavailable. Try a longer search term or open the website.");
        return ArrayOf(response,"mods").Where(x=>Number(x,"id")>0).Take(40).Select(CurseSummary).ToList();
    }

    public async Task<List<AddonRelease>> ContentVersions(Profile p,ContentKind kind,Pack project,CancellationToken ct)
    {
        if (kind==ContentKind.Mod && p.Loader=="Vanilla") return [];
        if(kind==ContentKind.DataPack && !SupportsDataPacks(p)) return [];
        string loader=kind==ContentKind.DataPack?"datapack":Loader(p);
        var result=new List<AddonRelease>();
        if (project.Source==MR)
        {
            var query="game_versions="+Escape(JsonSerializer.Serialize(new[]{p.Game}))+"&include_changelog=false";
            if (kind is ContentKind.Mod or ContentKind.DataPack) query+="&loaders="+Escape(JsonSerializer.Serialize(new[]{loader}));
            var data=await Json($"{ModrinthUrl}/project/{Escape(project.Id)}/version?{query}",ct);
            foreach (var v in data.EnumerateArray())
            {
                if (Text(v,"project_id")!=project.Id || !Contains(v,"game_versions",p.Game) || Text(v,"version_type")=="alpha" ||
                    (kind!=ContentKind.DataPack && Text(v,"environment")=="server_only") || Text(v,"status") is "draft" or "archived") continue;
                if (kind is ContentKind.Mod or ContentKind.DataPack && !Contains(v,"loaders",loader)) continue;
                if (kind==ContentKind.ResourcePack && !Contains(v,"loaders","minecraft")) continue;
                var ext=kind==ContentKind.Mod ? ".jar" : ".zip";
                var f=ArrayOf(v,"files").Where(x=>Text(x,"filename").EndsWith(ext,StringComparison.OrdinalIgnoreCase) &&
                    Text(x,"file_type") is not ("required-resource-pack" or "optional-resource-pack"))
                    .OrderByDescending(x=>Text(x,"primary")=="True").FirstOrDefault();
                if (f.ValueKind!=JsonValueKind.Object || Text(f,"url")=="") continue;
                result.Add(new(project,kind,Text(v,"id"),Text(v,"version_number"),p.Game,p.Loader,
                    Text(f,"filename"),Number(f,"size"),Text(f,"url"),Digest(f),v));
            }
            return result.OrderByDescending(x=>Text(x.Data,"version_type")=="release").ToList();
        }
        if (project.Source!=Curse || kind!=ContentKind.Mod || !uint.TryParse(project.Id,out _)) return [];
        var cf=await Json($"{ModIndex}/mod/{project.Id}/versions/{Escape(p.Game)}/{Escape(loader)}",ct);
        foreach (var v in ArrayOf(cf,"versions"))
        {
            var tags=ArrayOf(v,"targets").ToArray();
            if (!tags.Any(t=>Text(t,"name")=="minecraft" && Text(t,"version")==p.Game) ||
                !tags.Any(t=>Text(t,"type")=="modloader" && Text(t,"name").Equals(loader,StringComparison.OrdinalIgnoreCase)) ||
                Text(v,"type")=="alpha" || Text(v,"serveronly")=="True" || Text(v,"url")=="" ||
                !Text(v,"name").EndsWith(".jar",StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(new(project,kind,Text(v,"id"),Text(v,"version"),p.Game,p.Loader,Text(v,"name"),
                Number(v,"size"),Text(v,"url"),Digest(v),v));
        }
        return result.OrderByDescending(x=>Text(x.Data,"type")=="release").ThenByDescending(x=>Number(x.Data,"updated")).ToList();
    }

    public async Task<AddonRelease> MatchingPack(Profile target,AddonRelease selected,CancellationToken ct)
    {
        if(selected.Kind is ContentKind.Mod or ContentKind.DataPack || selected.Project.Source!=MR)
            throw new IOException("Select a Modrinth shader or texture pack.");
        var options=await ContentVersions(target,selected.Kind,selected.Project,ct);
        return options.FirstOrDefault(f=>f.Id==selected.Id) ?? options.FirstOrDefault(f=>f.Label==selected.Label)
            ?? options.FirstOrDefault() ?? throw new IOException($"No compatible release for Minecraft {target.Game}. Uncheck this version or choose another pack.");
    }

    // Only follow dependencies explicitly marked required. A version pin never falls back to another build.
    public async Task<List<AddonRelease>> WithDependencies(Profile p,AddonRelease selected,CancellationToken ct)
    {
        var files=new Dictionary<string,AddonRelease>();
        async Task Visit(AddonRelease release)
        {
            ct.ThrowIfCancellationRequested();
            if (release.Game!=p.Game || release.Loader!=p.Loader) throw new IOException("The instance has changed.");
            if (!files.TryAdd(release.Project.Id,release)) return;
            if (files.Count>32) throw new IOException("Too many dependencies. Review this project on the provider's site.");
            if (release.Kind is not (ContentKind.Mod or ContentKind.DataPack)) return;
            bool mr=release.Project.Source==MR;
            foreach (var dep in ArrayOf(release.Data,"dependencies"))
            {
                if (mr ? Text(dep,"dependency_type")!="required" : Text(dep,"required")!="True") continue;
                string id=Text(dep,mr?"project_id":"id");
                string pin=mr?Text(dep,"version_id"):"";
                if (!TechKey(id)) throw new IOException("Missing project ID on a required dependency. Check the provider's page.");
                if (files.TryGetValue(id,out var previous))
                {
                    if (pin!="" && pin!=previous.Id) throw new IOException("Conflicting dependency versions. No files changed.");
                    continue;
                }
                var options=await ContentVersions(p,release.Kind,new(release.Project.Source,id,id,"","",0,default),ct);
                var choice=options.FirstOrDefault(x=>pin=="" || pin==x.Id);
                if (choice==null) throw new IOException($"No matching release for required project {id}. Check the provider's page.");
                await Visit(choice);
            }
        }
        await Visit(selected);
        return files.Values.ToList();
    }
}
