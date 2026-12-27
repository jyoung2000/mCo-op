using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed partial class PackCatalog
{
    private static Pack CurseSummary(JsonElement x) =>
        new(Curse,Text(x,"id"),Text(x,"name"),Text(x,"synopsis"),Square(x),Number(x,"installs"),x);

    private async Task<Pack> CurseProject(string id,CancellationToken ct)
    {
        var x=await Json($"{CurseUrl}/{id}",ct);
        if (Text(x,"status")!="success" || Text(x,"id")!=id || Text(x,"type")!="modpack")
            throw new IOException("The selected project is not an available CurseForge modpack.");
        return CurseSummary(x);
    }

    private async Task<List<Pack>> SearchCurse(string query,CancellationToken token,JsonElement? index=null)
    {
        if (query.Length==0)
        {
            var page=await Json("https://api.modpacks.ch/public/curseforge/browse/popular",token);
            return page.GetProperty("packs").EnumerateArray().Where(x=>Number(x,"id")>0).Take(32).Select(CurseSummary).ToList();
        }
        var found=index??await Json($"{FtbUrl}/search/20?term={query}",token);
        if (!found.TryGetProperty("curseforge",out var ids)) return [];
        using var gate=new SemaphoreSlim(5);
        var results=await Task.WhenAll(ids.EnumerateArray().Take(20).Select(async id=>
        {
            await gate.WaitAsync(token);
            try { return await CurseProject(id.GetInt32().ToString(),token); }
            catch (HttpRequestException e) when (e.StatusCode==System.Net.HttpStatusCode.NotFound) { return null; }
            catch (IOException) { return null; }
            finally { gate.Release(); }
        }));
        return results.OfType<Pack>().ToList();
    }

    private async Task<List<PackBuild>> CurseBuilds(Pack pack,CancellationToken token)
    {
        var x=pack.Data.TryGetProperty("versions",out _) ? pack.Data : (await CurseProject(pack.Id,token)).Data;
        var result=new List<PackBuild>();
        foreach (var entry in x.GetProperty("versions").EnumerateArray().OrderByDescending(e=>Number(e,"updated")))
        {
            if (Text(entry,"private")=="True" || Number(entry,"id")<=0 ||
                !entry.TryGetProperty("targets",out var targets) || targets.ValueKind!=JsonValueKind.Array) continue;
            var tags=targets.EnumerateArray().ToArray();
            foreach (var game in tags.Where(t=>Text(t,"name")=="minecraft"))
            foreach (var loader in tags.Where(t=>Text(t,"type")=="modloader"))
                if (Supported(Text(game,"version"),Text(loader,"name")) is {} type)
                    result.Add(new(pack,Text(entry,"name"),type.Game,type.Loader,entry));
        }
        return result;
    }

    private static bool TechKey(string id) => Regex.IsMatch(id,@"\A[A-Za-z0-9_-][A-Za-z0-9_.-]{0,159}\z");
    private async Task<Pack> TechnicProject(string id,CancellationToken ct)
    {
        if (!TechKey(id)) throw new IOException("Invalid Technic pack.");
        var p=await Json($"{TechUrl}/modpack/{id}?build=999",ct);
        if (Text(p,"name")!=id || Text(p,"isServer")=="True") throw new IOException("Unknown Technic client pack.");
        return new(Technic,id,Text(p,"displayName"),Text(p,"description"),
            p.TryGetProperty("icon",out var image)?Text(image,"url"):"",Number(p,"installs"),p);
    }

    private async Task<List<Pack>> SearchTechnic(string q,CancellationToken token)
    {
        var data=await Json($"{TechUrl}/search?q={(q==""?"tekkit":q)}&build=999",token);
        return data.GetProperty("modpacks").EnumerateArray().Where(x=>TechKey(Text(x,"slug")))
            .Select(x=>new Pack(Technic,Text(x,"slug"),Text(x,"name"),
                Text(x,"slug") is "tekkit-2" or "tekkit-smp" ? "Tekkit • Minecraft 1.12.2 with Forge" : "Select to check supported versions.",
                Text(x,"iconUrl"),0,default))
            .OrderBy(x=>x.Id switch { "tekkit-2"=>0, "tekkit-smp"=>1,_=>2 }).Take(24).ToList();
    }

    private async Task<List<PackBuild>> TechnicBuilds(Pack pack,CancellationToken ct)
    {
        var project=pack.Data.ValueKind==JsonValueKind.Object?pack:await TechnicProject(pack.Id,ct);
        var game=Text(project.Data,"minecraft");
        if (Supported(game,"Forge")==null)
            throw new IOException($"This pack uses Minecraft {game}. Choose Tekkit 2 or Tekkit SMP for MCo-op on 1.12.2.");
        if (Text(project.Data,"solder").TrimEnd('/')!="https://solder.technicpack.net/api")
            throw new IOException("This pack uses a separate distribution server. Choose a Technic-hosted Solder pack.");
        var data=await Json($"{Solder}/{pack.Id}",ct);
        if (Text(data,"name")!=pack.Id) throw new IOException("Incorrect Technic pack.");
        return data.GetProperty("builds").EnumerateArray().Select(s=>s.ToString()).Where(TechKey).Reverse()
            .OrderByDescending(s=>s==Text(data,"recommended")).Select(s=>new PackBuild(project,s,game,"Forge",data)).ToList();
    }
}
