using System.IO.Compression;
using System.Text.Json;

namespace MCoop;

public sealed partial class PackCatalog
{
    public sealed class RestrictedFileException() : IOException("A required file needs approval through the included importer.");

    private static void AddEntries(ZipArchive zip,List<Item> items,string prefix="")
    {
        if (zip.Entries.Count>32000) throw new IOException("Too many archive entries.");
        foreach (var entry in zip.Entries)
        {
            var key=entry.FullName.Replace('\\','/');
            if (!key.StartsWith(prefix,StringComparison.Ordinal) || key.EndsWith('/')) continue;
            var path=Relative(key[prefix.Length..]);
            if (path.StartsWith("bin/",StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("libraries/",StringComparison.OrdinalIgnoreCase) ||
                ((entry.ExternalAttributes>>16)&0xf000)==0xa000 || entry.Length>MaxFile || items.Count>=32000)
                throw new IOException("Unexpected runtime or oversized entry in the modpack.");
            items.Add(new(path,"",entry.Length,"",entry));
        }
    }

    private async Task<string> InstallTechnic(PackBuild build,Func<InstanceType,List<Item>,Task<string>> finish,
        IProgress<string>? progress,CancellationToken ct)
    {
        if (!TechKey(build.Pack.Id) || !TechKey(build.Name)) throw new IOException("Invalid Technic release.");
        var data=await Json($"{Solder}/{build.Pack.Id}/{build.Name}",ct);
        if (Text(data,"minecraft")!=build.Game || build.Loader!="Forge")
            throw new IOException("This Technic release needs a different Minecraft version or loader.");
        var mods=data.GetProperty("mods").EnumerateArray().ToArray();
        if (mods.Length is <1 or >1200) throw new IOException("Invalid Technic package count.");
        var forge=mods.Where(m=>Text(m,"name")=="forge").ToArray();
        var loader=forge.Length==1 ? Text(forge[0],"version") : Text(data,"forge");
        var type=Pin(build,loader);
        // The instance's Forge component supplies bin/modpack.jar. Never install a second loader.
        var parts=new List<Item>();
        foreach (var m in mods)
        {
            if (Text(m,"name")=="forge") continue;
            var url=Checked(Text(m,"url"));
            var hash=Text(m,"md5");
            long size=Number(m,"filesize",-1);
            if (hash.Length!=32 || !hash.All(Uri.IsHexDigit) || size is <=0 or >MaxFile ||
                url.Host!="mirror-mods.technicpack.net" || !url.AbsolutePath.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
                throw new IOException("Unverified Technic component.");
            parts.Add(new($"{parts.Count}.zip",url.AbsoluteUri,size,hash));
        }
        if (parts.Sum(m=>m.Size)>MaxTotal) throw new IOException("Technic pack size exceeds limit.");
        var temp=Directory.CreateTempSubdirectory("mcoop-technic-").FullName;
        var archives=new List<ZipArchive>();
        try
        {
            int count=0;
            await Parallel.ForEachAsync(parts,new ParallelOptions { CancellationToken=ct,MaxDegreeOfParallelism=6 },
                async(part,stopping)=>
                {
                    await Download(part,Path.Combine(temp,part.Path),stopping);
                    progress?.Report($"Downloaded {Interlocked.Increment(ref count)} of {parts.Count} Technic packages");
                });
            var items=new List<Item>();
            foreach (var part in parts)
            {
                ct.ThrowIfCancellationRequested();
                var zip=ZipFile.OpenRead(Path.Combine(temp,part.Path));
                archives.Add(zip);
                AddEntries(zip,items);
            }
            return await finish(type,items);
        }
        finally
        {
            foreach (var zip in archives) zip.Dispose();
            Directory.Delete(temp,true);
        }
    }

    private async Task<string> InstallCurse(PackBuild build,Func<InstanceType,List<Item>,Task<string>> finish,CancellationToken ct)
    {
        var fileId=Number(build.Data,"id");
        var data=await Json($"{CurseUrl}/{build.Pack.Id}/{fileId}",ct);
        if (Text(data,"status")!="success" || Number(data,"id")!=fileId || Text(data,"parent")!=build.Pack.Id ||
            Text(data,"private")=="True") throw new IOException("This CurseForge release is no longer available.");
        var files=data.GetProperty("files").EnumerateArray().ToArray();
        if (files.Length is 0 or >32000) throw new IOException("Invalid CurseForge file count.");
        var extract=files.Single(f=>Text(f,"type")=="cf-extract");
        if (Number(extract,"id")!=fileId) throw new IOException("Unexpected CurseForge archive.");
        var package=External("modpack.zip",Text(extract,"url"),Number(extract,"size",-1),Digest(extract));
        var temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".zip");
        try
        {
            await Download(package,temp,ct);
            using var zip=ZipFile.OpenRead(temp);
            var entry=zip.GetEntry("manifest.json");
            if (entry==null || entry.Length>8<<20) throw new IOException("Missing or oversized CurseForge manifest.");
            using var stream=entry.Open();
            using var doc=JsonDocument.Parse(stream);
            var manifest=doc.RootElement;
            var mc=manifest.GetProperty("minecraft");
            if (Text(manifest,"manifestType")!="minecraftModpack" || Number(manifest,"manifestVersion")!=1 ||
                Text(mc,"version")!=build.Game) throw new IOException("Incorrect Minecraft modpack manifest.");
            var loader=mc.GetProperty("modLoaders").EnumerateArray().OrderByDescending(x=>Text(x,"primary")=="True").First();
            var parts=Text(loader,"id").Split('-',2);
            if (parts.Length!=2 || Profile.LoaderName(parts[0])!=build.Loader)
                throw new IOException("The CurseForge manifest requires a different loader.");
            var type=Pin(build,parts[1]);
            var items=new List<Item>();
            var available=files.Where(x=>Text(x,"type")!="cf-extract").ToDictionary(f=>Number(f,"id"));
            foreach (var reference in manifest.GetProperty("files").EnumerateArray())
            {
                if (Text(reference,"required")=="False") continue;
                if (!available.TryGetValue(Number(reference,"fileID"),out var file) || Text(file,"url")=="")
                    throw new RestrictedFileException();
                if (Text(file,"serveronly")=="True") continue;
                var dir=Text(file,"path").TrimEnd('/');
                var name=Text(file,"name");
                if (dir is not ("mods" or "resourcepacks" or "shaderpacks") || name.IndexOfAny(['/','\\'])>=0)
                    throw new IOException("Unrecognized CurseForge file destination.");
                items.Add(External(dir+"/"+name,Text(file,"url"),Number(file,"size",-1),Digest(file)));
            }
            var overrides=Text(manifest,"overrides");
            if (overrides!="") AddEntries(zip,items,Relative(overrides.TrimEnd('/'))+"/");
            return await finish(type,items);
        }
        finally { File.Delete(temp); }
    }
}
