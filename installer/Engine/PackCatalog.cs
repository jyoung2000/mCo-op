using System.Net;
using System.Text.Json;

namespace MCoop;

public sealed record Pack(string Source, string Id, string Name, string Summary, string Icon, long Downloads, JsonElement Data)
{
    internal string? RequestedVersion { get; init; }
}
public sealed record PackBuild(Pack Pack, string Name, string Game, string Loader, JsonElement Data)
{
    public string Label => $"{Game}  •  {Loader}  •  {Name}";
}

public sealed partial class PackCatalog
{
    public const string MR = "Modrinth", Ftb = "Feed The Beast", Curse = "CurseForge", Technic = "Technic";
    private const string CurseUrl = "https://api.feed-the-beast.com/v1/modpacks/public/curseforge";
    private const string TechUrl = "https://api.technicpack.net";
    private const string Solder = "https://solder.technicpack.net/api/modpack";
    private const string ModrinthUrl = "https://api.modrinth.com/v2";
    private const string FtbUrl = "https://api.feed-the-beast.com/v1/modpacks/public/modpack";
    private static readonly HttpClient Default = new(new HttpClientHandler {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All,
        MaxConnectionsPerServer = 8 }) { Timeout = TimeSpan.FromMinutes(3) };
    private readonly HttpClient http;
    public PackCatalog() : this(Default) {}
    internal PackCatalog(HttpClient http) => this.http = http;
    private static string Text(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v.ToString() : "";
    private static long Number(JsonElement e, string key, long fallback = 0) =>
        long.TryParse(Text(e,key), out var n) ? n : fallback;

    internal static Uri Checked(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var u) || u.Scheme != "https" || !u.IsDefaultPort ||
            u.UserInfo != "" || u.Host is not ("api.modpacks.ch" or "api.cfwidget.com" or "api.technicpack.net" or "cdn.technicpack.net" or
            "solder.technicpack.net" or "mirror-mods.technicpack.net" or "api.modrinth.com" or "cdn.modrinth.com" or "cdn-raw.modrinth.com" or
            "api.feed-the-beast.com" or "cdn.feed-the-beast.com" or "files.feed-the-beast.com" or
            "edge.forgecdn.net" or "mediafilez.forgecdn.net" or "media.forgecdn.net" or "mediafiles.forgecdn.net" or
            "github.com" or "objects.githubusercontent.com" or "release-assets.githubusercontent.com" or "raw.githubusercontent.com"))
            throw new IOException("The pack references an unapproved download location.");
        return u;
    }

    private async Task Copy(string url, Stream output, long limit, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(4));
        var uri = Checked(url);
        for (int i=0;i<6;i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("MCo-op-Launcher/0.1.23 (+https://github.com/jyoung2000/mCo-op)");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is {} next)
            {
                uri = Checked(new Uri(uri,next).AbsoluteUri);
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new IOException("Download exceeds its declared size.");
            using var input = await response.Content.ReadAsStreamAsync(deadline.Token);
            await Transfer(input,output,limit,deadline.Token);
            return;
        }
        throw new IOException("Too many pack redirects.");
    }

    private static async Task Transfer(Stream input, Stream output, long limit, CancellationToken token)
    {
        var buffer = new byte[65536];
        int n;
        while ((n = await input.ReadAsync(buffer,token)) != 0)
        {
            limit -= n;
            if (limit < 0) throw new IOException("A pack file exceeds its size limit.");
            await output.WriteAsync(buffer.AsMemory(0,n),token);
        }
    }

    private async Task<JsonElement> Json(string url, CancellationToken token)
    {
        using var bytes = new MemoryStream();
        await Copy(url,bytes,28L<<20,token);
        using var doc = JsonDocument.Parse(bytes.ToArray());
        return doc.RootElement.Clone();
    }

    public async Task<byte[]> Artwork(Pack pack, CancellationToken token)
    {
        using var bytes = new MemoryStream();
        await Copy(pack.Icon,bytes,3<<20,token);
        return bytes.ToArray();
    }

    public async Task<List<Pack>> Search(string source, string term, CancellationToken token)
    {
        term = term.Trim();
        if (LooksLikeLink(term)) return [await ResolveLink(term,token)];
        string q = Uri.EscapeDataString(term);
        if (source==Curse) return await SearchCurse(q,token);
        if (source==Technic) return await SearchTechnic(q,token);
        if (source == MR)
        {
            var games = PrismInstances.Modded.Select(x => "versions:" + x.Game).Distinct().ToArray();
            var facets = Uri.EscapeDataString(JsonSerializer.Serialize(new string[][] { ["project_type:modpack"], games }));
            var mr = await Json($"{ModrinthUrl}/search?query={q}&limit=24&facets={facets}",token);
            return mr.GetProperty("hits").EnumerateArray().Select(x =>
                new Pack(MR,Text(x,"project_id"), Text(x,"title"),Text(x,"description"),
                    Text(x,"icon_url"),Number(x,"downloads"),default)).ToList();
        }
        if (source != Ftb) throw new ArgumentException("Unknown provider");
        var hits = await Json(FtbUrl + (q=="" ? "/popular/installs/15" : "/search/20?term="+q),token);
        return await FtbResults(hits,token);
    }

    private async Task<List<Pack>> FtbResults(JsonElement hits,CancellationToken token)
    {
        if (!hits.TryGetProperty("packs",out var ids)) return [];
        using var gate = new SemaphoreSlim(4);
        var results = await Task.WhenAll(ids.EnumerateArray().Take(20).Select(async id =>
        {
            await gate.WaitAsync(token);
            try
            {
                var x = await Json($"{FtbUrl}/{id.GetInt32()}",token);
                if (Text(x,"status")!="success" || !FtbBuilds(x).Any()) return null;
                var icon = x.GetProperty("art").EnumerateArray().FirstOrDefault(a=>Text(a,"type")=="square");
                return new Pack(Ftb, id.ToString(),Text(x,"name"),Text(x,"synopsis"),Text(icon,"url"),Number(x,"installs"),x);
            }
            catch (HttpRequestException) { return null; }
            finally { gate.Release(); }
        }));
        return results.OfType<Pack>().ToList();
    }

    private static IEnumerable<(JsonElement data,InstanceType type)> FtbBuilds(JsonElement project)
    {
        foreach (var b in project.GetProperty("versions").EnumerateArray().OrderByDescending(x=>Number(x,"released")))
        {
            if (Text(b,"private")=="True" || !b.TryGetProperty("targets",out _)) continue;
            if (FtbType(b) is {} type) yield return (b,type);
        }
    }
    private static InstanceType? FtbType(JsonElement json)
    {
        var targets = json.GetProperty("targets").EnumerateArray();
        var game = Text(targets.FirstOrDefault(x=>Text(x,"name")=="minecraft"),"version");
        var loader = targets.FirstOrDefault(x=>Text(x,"type")=="modloader");
        return Supported(game,Text(loader,"name"));
    }
    private static InstanceType? Supported(string game,string loader) =>
        PrismInstances.Modded.FirstOrDefault(t=>t.Game==game && t.Loader.Equals(loader,StringComparison.OrdinalIgnoreCase));

    public async Task<List<PackBuild>> Versions(Pack pack, CancellationToken token)
    {
        var options = await AllVersions(pack,token);
        if (pack.RequestedVersion is not {} pin) return options;
        var exact = options.Where(b=>Text(b.Data,"id")==pin || (pack.Source==Technic && b.Name==pin)).ToList();
        if (pack.Source==MR && exact.Count==0)
            exact = options.Where(b=>b.Name==pin).ToList();
        if (exact.Count==0) throw new IOException("This linked version is unavailable or unsupported. Try the project link for other versions.");
        return exact;
    }

    private async Task<List<PackBuild>> AllVersions(Pack pack, CancellationToken token)
    {
        if (pack.Source==Technic) return await TechnicBuilds(pack,token);
        if (pack.Source==Curse) return await CurseBuilds(pack,token);
        if (pack.Source==Ftb) return FtbBuilds(pack.Data).Select(b=>
            new PackBuild(pack,Text(b.data,"name"),b.type.Game,b.type.Loader,b.data)).ToList();
        var data = await Json($"{ModrinthUrl}/project/{Uri.EscapeDataString(pack.Id)}/version",token);
        var result = new List<PackBuild>();
        foreach (var b in data.EnumerateArray())
        {
            if (Text(b,"version_type")=="alpha" || !b.GetProperty("files").EnumerateArray().Any(f=>
                Text(f,"filename").EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))) continue;
            foreach (var game in b.GetProperty("game_versions").EnumerateArray())
            foreach (var loader in b.GetProperty("loaders").EnumerateArray())
                if (Supported(game.ToString(),loader.ToString()) is {} choice)
                    result.Add(new(pack,Text(b,"version_number"),choice.Game,choice.Loader,b));
        }
        return result;
    }
}
