using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed partial class PackCatalog
{
    private sealed record Item(string Path, string Url, long Size, string Hash, ZipArchiveEntry? Entry = null);
    private const long MaxFile = 512L << 20;
    private const long MaxTotal = 10L << 30;

    internal static string Relative(string path)
    {
        path = path.Replace('\\','/');
        if (path.StartsWith("./",StringComparison.Ordinal)) path=path[2..];
        if (path.Length is 0 or > 480 || path.Split('/').Any(p => p is "" or "." or ".." || p.EndsWith('.') ||
            p.EndsWith(' ') || p.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c)) ||
            Regex.IsMatch(p,@"(?i)^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)")) ||
            Regex.IsMatch(path,@"(?i)\.(exe|dll|msi|cmd|bat|vbs|com|ps1|scr|lnk|url|hta)$"))
            throw new IOException("Unsafe pack file path.");
        return path;
    }

    internal static InstanceType Pin(PackBuild build,string requested)
    {
        var required = Supported(build.Game,build.Loader) ?? throw new IOException("Unsupported modpack.");
        requested = Profile.NormalizeVersion(requested, build.Game);
        if (!Version.TryParse(requested, out var have)) throw new IOException("Unknown mod loader version.");
        var minimum = Version.Parse(required.LoaderVersion);
        if (!Release.SameSeries(build.Loader,have,minimum)) throw new IOException("Unsupported loader series.");
        var selected = have < minimum ? required : required with { LoaderVersion = requested };
        var p = new Profile("Prism Launcher","Pack","",selected.Game,selected.Loader,selected.LoaderVersion);
        if (Release.For(p)?.Accepts(p)!=true) throw new IOException("Unsupported loader series.");
        return selected;
    }

    private static Item External(string path, string url, long size, string digest)
    {
        if (size is <0 or >MaxFile || digest.Length is not (128 or 64 or 40) || !digest.All(Uri.IsHexDigit))
            throw new IOException($"Unverifiable or oversized file in pack: {Path.GetFileName(path)}");
        return new(Relative(path),Checked(url).AbsoluteUri,size,digest);
    }

    private static string Digest(JsonElement file)
    {
        if (file.TryGetProperty("hashes",out var hashes))
            foreach (var method in new[] {"sha512","sha256","sha1"})
                if (Text(hashes,method) is { Length: >0 } hash) return hash;
        return Text(file,"sha1");
    }

    private async Task Download(Item item, string file, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                await using var stream = new FileStream(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true);
                await Copy(item.Url,stream,item.Size,token);
                if (stream.Length != item.Size) throw new IOException($"Unexpected file size for {item.Path}.");
                stream.Position = 0;
                var hash = item.Hash.Length switch
                {
                    128 => await SHA512.HashDataAsync(stream,token),
                    64 => await SHA256.HashDataAsync(stream,token),
                    // Official Technic Solder provides MD5 for component integrity over HTTPS.
                    32 => await MD5.HashDataAsync(stream,token),
                    _ => await SHA1.HashDataAsync(stream,token)
                };
                if (!Convert.ToHexString(hash).Equals(item.Hash,StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"Download verification failed for {item.Path}.");
                return;
            }
            catch (HttpRequestException ex) when (attempt < 2 && (ex.StatusCode == null || (int)ex.StatusCode >= 500))
            {
                File.Delete(file);
                await Task.Delay(500 * (attempt+1),token);
            }
        }
    }

    private static (InstanceType type,List<Item> items) FtbFiles(PackBuild build,JsonElement version)
    {
        var loader = version.GetProperty("targets").EnumerateArray().First(t=>Text(t,"type")=="modloader");
        var match = FtbType(version);
        if (match?.Game!=build.Game || match.Loader!=build.Loader || Text(version,"id")!=Text(build.Data,"id"))
            throw new IOException("The FTB release changed. Select a version again.");
        var result = new List<Item>();
        foreach (var file in version.GetProperty("files").EnumerateArray())
        {
            if (Text(file,"serveronly")=="True" || Text(file,"optional")=="True") continue;
            string path = Text(file,"path").TrimEnd('/');
            if (path==".") path="";
            result.Add(External((path.Length==0?"":path+"/")+Text(file,"name"),Text(file,"url"),Number(file,"size",-1),Digest(file)));
        }
        return (Pin(build,Text(loader,"version")),result);
    }

    private static (InstanceType type,List<Item> items) MrFiles(PackBuild build,ZipArchive zip)
    {
        if (zip.Entries.Count > 32000) throw new IOException("Too many modpack entries.");
        var index = zip.GetEntry("modrinth.index.json") ?? throw new IOException("Missing Modrinth manifest.");
        if (index.Length > (20<<20)) throw new IOException("Oversized Modrinth manifest.");
        using var input = index.Open();
        using var doc = JsonDocument.Parse(input);
        var manifest = doc.RootElement;
        var deps = manifest.GetProperty("dependencies");
        var key = build.Loader=="Fabric" ? "fabric-loader" : build.Loader.ToLowerInvariant();
        if (Text(manifest,"game")!="minecraft" || Number(manifest,"formatVersion")!=1 ||
            Text(deps,"minecraft")!=build.Game || Text(deps,key)=="" || Text(deps,"quilt-loader")!="")
            throw new IOException("The Modrinth pack requires a different game or loader.");
        var items = new Dictionary<string,Item>(StringComparer.OrdinalIgnoreCase);
        foreach(var file in manifest.GetProperty("files").EnumerateArray())
        {
            if (file.TryGetProperty("env",out var env) && Text(env,"client") is "unsupported" or "optional") continue;
            var url = file.GetProperty("downloads").EnumerateArray().FirstOrDefault().ToString();
            var item = External(Text(file,"path"),url,Number(file,"fileSize",-1),Digest(file));
            if (!items.TryAdd(item.Path,item)) throw new IOException("Duplicate modpack download path.");
        }
        foreach (var prefix in new[] { "overrides/", "client-overrides/" })
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries)
            {
                if (!entry.FullName.StartsWith(prefix,StringComparison.Ordinal) || entry.FullName.EndsWith('/')) continue;
                var path = Relative(entry.FullName[prefix.Length..]);
                if (!seen.Add(path) || entry.Length > MaxFile || ((entry.ExternalAttributes>>16)&0xf000)==0xa000)
                    throw new IOException("Invalid override file.");
                items[path]=new(path,"",entry.Length,"",entry);
            }
        }
        return (Pin(build,Text(deps,key)),items.Values.ToList());
    }

    public async Task<string> Install(PackBuild build,string library,string name,IProgress<string>? status,CancellationToken token,
        byte[]? cover=null)
    {
        token.ThrowIfCancellationRequested();
        PrismInstances.Destination(library,name);
        status?.Report("Verifying the pack manifest…");
        async Task<string> Finish(InstanceType type,List<Item> items)
        {
            if (items.Count is 0 or > 32000 || items.Sum(i=>i.Size)>MaxTotal) throw new IOException("Empty or oversized pack.");
            return await PrismInstances.CreateAsync(library,name,type,async (dir,ct) =>
            {
                var game = Path.Combine(dir,"minecraft");
                string Destination(Item item)
                {
                    var file = Path.GetFullPath(Path.Combine(game,item.Path));
                    if (!file.StartsWith(game+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Invalid destination.");
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    return file;
                }
                int count=0;
                void Progress()
                {
                    int i=Interlocked.Increment(ref count);
                    if (i%Math.Max(1,items.Count/180)==0 || i==items.Count) status?.Report($"Verified {i:N0} of {items.Count:N0} files");
                }
                if (items.Select(i=>i.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Count)
                    throw new IOException("Duplicate destination in pack.");
                foreach(var item in items.Where(x=>x.Entry!=null))
                {
                    ct.ThrowIfCancellationRequested();
                    using var input=item.Entry!.Open();
                    await using var output=new FileStream(Destination(item),FileMode.CreateNew,FileAccess.Write);
                    await Transfer(input,output,item.Size,ct);
                    if (output.Length!=item.Size) throw new IOException("Incomplete override.");
                    Progress();
                }
                await Parallel.ForEachAsync(items.Where(x=>x.Entry==null),new ParallelOptions {
                    MaxDegreeOfParallelism=6,CancellationToken=ct },async(item,stopping)=>
                {
                    await Download(item,Destination(item),stopping);
                    Progress();
                });
                await File.WriteAllTextAsync(Path.Combine(dir,"mcoop-pack.json"),JsonSerializer.Serialize(new{
                    provider=build.Pack.Source,project=build.Pack.Id,pack=build.Pack.Name,version=build.Name,loader=type.LoaderVersion }),ct);
                if (cover is { Length: >0 and <= 3145728 }) await File.WriteAllBytesAsync(Path.Combine(dir,"mcoop-cover.png"),cover,ct);
                status?.Report("Installing MCo-op and checking required dependencies…");
            },token);
        }
        if (build.Pack.Source==Technic) return await InstallTechnic(build,Finish,status,token);
        if (build.Pack.Source==Curse) return await InstallCurse(build,Finish,token);
        if (build.Pack.Source==Ftb)
        {
            var version=await Json($"{FtbUrl}/{build.Pack.Id}/{Text(build.Data,"id")}",token);
            var parsed=FtbFiles(build,version);
            return await Finish(parsed.type,parsed.items);
        }
        if (build.Pack.Source!=MR) throw new IOException("Unknown pack source.");
        var file=build.Data.GetProperty("files").EnumerateArray().Where(f=>Text(f,"filename").EndsWith(".mrpack",StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f=>Text(f,"primary")=="True").First();
        var archive=External("project.mrpack",Text(file,"url"),Number(file,"size",-1),Digest(file));
        string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".mrpack");
        try
        {
            await Download(archive,temp,token);
            using var zip=ZipFile.OpenRead(temp);
            var parsed=MrFiles(build,zip);
            return await Finish(parsed.type,parsed.items);
        }
        finally { File.Delete(temp); }
    }
}
