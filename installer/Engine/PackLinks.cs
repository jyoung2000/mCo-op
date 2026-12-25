using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed partial class PackCatalog
{
    internal sealed record Link(string Source,string Id,string? Version=null,string? Slug=null);

    public static bool LooksLikeLink(string text) => text.Trim().Contains("://",StringComparison.Ordinal)
        || text.TrimStart().StartsWith("www.",StringComparison.OrdinalIgnoreCase);

    // Links are identifiers only. Never fetch user-entered URLs or forward their query strings.
    internal static Link ParseLink(string text)
    {
        static IOException Invalid() => new("Paste a Modrinth, FTB, CurseForge or Technic modpack link.");
        static string Slug(string s) => Regex.IsMatch(s,@"\A[a-zA-Z0-9_-][a-zA-Z0-9._-]{0,158}\z") ? s : throw Invalid();
        static string Id(string s) => Regex.IsMatch(s,@"\A[1-9][0-9]{0,9}\z") ? s : throw Invalid();
        text=text.Trim();
        if (text.StartsWith("www.",StringComparison.OrdinalIgnoreCase)) text="https://"+text;
        if (text.Length>2048 || text.Contains('\\') || !Uri.TryCreate(text,UriKind.Absolute,out var url) ||
            url.UserInfo!="" || !url.IsDefaultPort) throw Invalid();
        string? Query(string key)
        {
            var values=url.Query.TrimStart('?').Split('&').Where(s=>s.StartsWith(key+"=",StringComparison.OrdinalIgnoreCase)).ToArray();
            return values.Length switch { 0=>null, 1=>Id(values[0][(key.Length+1)..]), _=>throw Invalid() };
        }
        if (url.Scheme=="curseforge" && url.Host=="install" && url.AbsolutePath.Trim('/')=="")
            return new(Curse,Query("addonId")??throw Invalid(),Query("fileId")??throw Invalid());
        if (url.Scheme!="https") throw Invalid();
        string host=url.Host.StartsWith("www.",StringComparison.Ordinal) ? url.Host[4..] : url.Host;
        var parts=url.AbsolutePath.Trim('/').Split('/').Select(Uri.UnescapeDataString).ToArray();
        if (host=="modrinth.com")
        {
            if (parts is ["modpack",_] or ["modpack",_, "versions"]) return new(MR,Slug(parts[1]));
            if (parts is ["modpack",var p,"version",var v] && v.Length is >0 and <= 160 && !v.Any(char.IsControl))
                return new(MR,Slug(p),v);
        }
        if (host=="cdn.modrinth.com" && parts is ["data",var mod,"versions",var version,var name] &&
            name.EndsWith(".mrpack",StringComparison.OrdinalIgnoreCase)) return new(MR,Slug(mod),Slug(version));
        if (host=="feed-the-beast.com" && parts.Length>=2 && parts[0]=="modpacks")
        {
            var id=Id(parts[1].Split('-')[0]);
            if (parts.Length==2 || parts is [_,_,"versions"]) return new(Ftb,id,Query("version"));
            if (parts is [_,_,"versions",var ver]) return new(Ftb,id,Id(ver));
        }
        if (host=="curseforge.com" && parts.Length>=3 && parts[0]=="minecraft" && parts[1]=="modpacks")
        {
            var slug=Slug(parts[2]);
            if (parts.Length==3 || parts is [_,_,_,"files"] or [_,_,_,"files","all"] or [_,_,_,"download"])
                return new(Curse,"",null,slug);
            if (parts is [_,_,_,"files" or "download",var file]) return new(Curse,"",Id(file),slug);
        }
        if (host is "technicpack.net" or "api.technicpack.net" && parts is ["modpack",var tech])
            return new(Technic,Slug(Regex.Replace(tech,@"\.\d+$","")));
        if (host=="solder.technicpack.net" && parts is ["api","modpack",var pack,var build])
            return new(Technic,Slug(pack),Slug(build));
        throw Invalid();
    }

    private static string Square(JsonElement project) => project.TryGetProperty("art",out var art) && art.ValueKind==JsonValueKind.Array
        ? Text(art.EnumerateArray().FirstOrDefault(a=>Text(a,"type")=="square"),"url") : "";

    private async Task<Pack> ResolveLink(string text,CancellationToken ct)
    {
        var link=ParseLink(text);
        var id=link.Id;
        Pack result;
        if (link.Source==Technic) result=await TechnicProject(id,ct);
        else if (link.Source==Curse)
        {
            if (link.Slug is {} slug)
            {
                var widget=await Json($"https://api.cfwidget.com/minecraft/modpacks/{slug}",ct);
                id=Number(widget,"id").ToString();
                if (id=="0") throw new IOException("Could not find that CurseForge project.");
            }
            result=await CurseProject(id,ct);
            if (link.Slug is {} expected && !result.Data.GetProperty("links").EnumerateArray().Any(l=>
                Text(l,"link").TrimEnd('/').Equals($"https://www.curseforge.com/minecraft/modpacks/{expected}",StringComparison.OrdinalIgnoreCase)))
                throw new IOException("The CurseForge project does not match this link.");
        }
        else if (link.Source==Ftb)
        {
            var x=await Json($"{FtbUrl}/{id}",ct);
            if (Text(x,"id")!=id || Text(x,"status")!="success") throw new IOException("Unknown FTB pack.");
            result=new(Ftb,id,Text(x,"name"),Text(x,"synopsis"),Square(x),Number(x,"installs"),x);
        }
        else
        {
            var x=await Json($"{ModrinthUrl}/project/{id}",ct);
            if (Text(x,"project_type")!="modpack" || Text(x,"id")=="") throw new IOException("This is not a Modrinth modpack.");
            result=new(MR,Text(x,"id"),Text(x,"title"),Text(x,"description"),Text(x,"icon_url"),Number(x,"downloads"),default);
        }
        return result with { RequestedVersion=link.Version };
    }
}
