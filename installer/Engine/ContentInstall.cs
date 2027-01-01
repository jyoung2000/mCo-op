using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed partial class PackCatalog
{
    public static string ContentDirectory(Profile p,ContentKind kind,string? world=null)
    {
        if (!Path.IsPathFullyQualified(p.Folder) || !Directory.Exists(p.Folder) || p.SetupIssue!=null)
            throw new IOException("The game directory has moved or needs setup. Rescan your library.");
        if (kind==ContentKind.Mod && p.Loader is not ("Fabric" or "NeoForge" or "Forge" or "Cleanroom"))
            throw new IOException("Choose a modded instance first. Vanilla stays mod-free.");
        var dir=Path.Combine(kind==ContentKind.DataPack?WorldFolder(p,world):p.Folder,DirectoryName(kind));
        Installer.CheckDirectory(dir);
        return dir;
    }

    public static string[] InstalledContent(Profile p,ContentKind kind,string? world=null)
    {
        var directory=ContentDirectory(p,kind,world);
        if (!Directory.Exists(directory)) return [];
        return Directory.EnumerateFileSystemEntries(directory)
            .Where(f=>kind==ContentKind.Mod ? f.EndsWith(".jar",StringComparison.OrdinalIgnoreCase) :
                f.EndsWith(".zip",StringComparison.OrdinalIgnoreCase) || Directory.Exists(f))
            .Select(f=>Path.GetFileName(f)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string ContentName(string name,ContentKind kind)
    {
        if (name.Length>200 || name.IndexOfAny(['/','\\'])>=0 ||
            !name.EndsWith(kind==ContentKind.Mod ? ".jar" : ".zip",StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a mod JAR or the appropriate pack ZIP.");
        return Relative(name);
    }

    internal static string[] InspectArchive(string file,Profile p,ContentKind kind)
    {
        using var zip=ZipFile.OpenRead(file);
        if (zip.Entries.Count is 0 or >100000 || zip.GetEntry("manifest.json")!=null && zip.GetEntry("modlist.html")!=null ||
            zip.GetEntry("modrinth.index.json")!=null) throw new IOException("Choose one mod, shader, data pack or resource pack. For modpacks use Modpacks.");
        if (zip.Entries.Any(e=>e.FullName.StartsWith('/') || e.FullName.Contains('\\') ||
            e.FullName.Contains(':') || e.FullName.Split('/').Contains("..") || ((e.ExternalAttributes>>16)&0xf000)==0xa000))
            throw new IOException("Unsafe archive path.");
        if (kind==ContentKind.DataPack)
        {
            InspectDataPack(zip,p);
            return [];
        }
        if (kind==ContentKind.ResourcePack)
        {
            var meta=zip.GetEntry("pack.mcmeta") ?? throw new IOException("This ZIP has no pack.mcmeta at its root.");
            using var json=JsonDocument.Parse(Installer.Metadata(meta),new JsonDocumentOptions { AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip });
            if (!json.RootElement.TryGetProperty("pack",out _) || !zip.Entries.Any(e=>e.FullName.StartsWith("assets/")))
                throw new IOException("This ZIP does not contain Minecraft resource assets.");
            return [];
        }
        if (kind==ContentKind.Shader)
        {
            if (!zip.Entries.Any(e=>e.FullName.StartsWith("shaders/") &&
                Path.GetExtension(e.FullName).ToLowerInvariant() is ".vsh" or ".fsh" or ".glsl" or ".csh"))
                throw new IOException("Choose a Java shader ZIP containing a shaders folder.");
            return [];
        }
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (p.Loader=="Fabric" && zip.GetEntry("fabric.mod.json") is {} fabric)
        {
            using var json=JsonDocument.Parse(Installer.Metadata(fabric),new JsonDocumentOptions{AllowTrailingCommas=true,CommentHandling=JsonCommentHandling.Skip});
            var manifest=json.RootElement;
            if (Text(manifest,"environment")=="server") throw new IOException("This mod only runs on a server.");
            ids.Add(Text(manifest,"id"));
        }
        if (p.Loader!="Fabric")
        {
            var path=p.Loader=="NeoForge" ? "META-INF/neoforge.mods.toml" : p.Game=="1.12.2" ? "mcmod.info" : "META-INF/mods.toml";
            if (zip.GetEntry(path) is {} meta)
            {
                var text=Installer.Metadata(meta);
                string pattern=path=="mcmod.info" ? """(?i)"modid"\s*:\s*"([^"]+)["]""" : """(?im)^\s*modId\s*=\s*['"]([a-z0-9_.-]+)['"]""";
                foreach (Match m in Regex.Matches(Regex.Split(text,@"(?mi)^\s*\[\[dependencies\.")[0],pattern))
                    ids.Add(m.Groups[1].Value);
            }
        }
        if (ids.Count==0 || ids.Contains("")) throw new IOException($"No {p.Loader} mod metadata found in {Path.GetFileName(file)}.");
        return ids.ToArray();
    }

    internal static HashSet<string> ExistingIds(Profile p,string dir)
    {
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in p.Game=="1.12.2"?new[]{dir,Path.Combine(dir,p.Game)}:new[]{dir})
        {
            Installer.CheckDirectory(folder);
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder,"*.jar"))
            {
                if (File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked mod file detected.");
                try { ids.UnionWith(InspectArchive(file,p,ContentKind.Mod)); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException) { /* Legacy mods may omit metadata. */ }
            }
        }
        return ids;
    }

    public static (AddonRelease? File,string Action) ModAction(Profile p,IReadOnlyList<AddonRelease> versions)
    {
        string folder=ContentDirectory(p,ContentKind.Mod);
        var matches=new List<(AddonRelease File,string Action)>();
        foreach(var group in versions.GroupBy(v=>v.Filename,StringComparer.OrdinalIgnoreCase))
        {
            var file=Path.Combine(folder,ContentName(group.Key,ContentKind.Mod));
            foreach(var path in new[]{file,file+".disabled"})
            {
                if(!File.Exists(path)) continue;
                if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked mod file detected.");
                var release=group.FirstOrDefault(v=>MatchesMod(path,v));
                if(release==null) throw new IOException(group.Key+" differs from the published file. Review installed mods.");
                matches.Add((release,path==file?"Disable":"Enable"));
            }
        }
        if(matches.Count>1) throw new IOException("Multiple copies found. Review installed mods first.");
        if(matches.Count==1) return matches[0];
        var latest=versions.Where(v=>Text(v.Data,"version_type")=="release")
            .OrderByDescending(v=>Text(v.Data,"date_published"),StringComparer.Ordinal).FirstOrDefault();
        if(latest!=null) return (latest,"Install");
        var beta=versions.Where(v=>Text(v.Data,"version_type")=="beta")
            .OrderByDescending(v=>Text(v.Data,"date_published"),StringComparer.Ordinal).FirstOrDefault();
        return (beta,beta==null?"Unavailable":"Install beta");
    }

    private static bool MatchesMod(string path,AddonRelease file)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length!=file.Size) return false;
        var bytes=file.Hash.Length switch
        {
            128=>System.Security.Cryptography.SHA512.HashData(stream),
            64=>System.Security.Cryptography.SHA256.HashData(stream),
            40=>System.Security.Cryptography.SHA1.HashData(stream),
            _=>throw new IOException("No supported mod checksum.")
        };
        return Convert.ToHexString(bytes).Equals(file.Hash,StringComparison.OrdinalIgnoreCase);
    }

    public static void ToggleMod(Profile p,string[] roots,AddonRelease file,bool enable,CancellationToken token)
    {
        if(file.Kind!=ContentKind.Mod || file.Project.Source!=MR || file.Game!=p.Game || file.Loader!=p.Loader)
            throw new IOException("Choose a compatible Modrinth mod.");
        Installer.WithInstallerLock(()=>
        {
            var current=Scanner.Scan(roots,token,only:p).Plans.SingleOrDefault();
            if(current==null || current.Profile!=p || current.SharedFolder)
                throw new IOException("Instance changed. Rescan the library.");
            Installer.RequireClosed(p);
            var folder=ContentDirectory(p,ContentKind.Mod);
            var active=Path.Combine(folder,ContentName(file.Filename,ContentKind.Mod));
            var disabled=active+".disabled";
            var source=enable?disabled:active;
            var target=enable?active:disabled;
            if(File.Exists(target) || !File.Exists(source) || File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint) ||
                !MatchesMod(source,file)) throw new IOException("Mod changed. Refresh Client mods.");
            var ids=InspectArchive(source,p,ContentKind.Mod);
            if(ids.Any(id=>id.ToLowerInvariant() is "dropin" or "e4mc" or "e4mc_minecraft" or "fabric-api"))
                throw new IOException("Manage core files from the instance card.");
            if(enable && ExistingIds(p,folder).Overlaps(ids)) throw new IOException("Another version is already active.");
            token.ThrowIfCancellationRequested();
            Installer.RequireClosed(p);
            File.Move(source,target);
            return true;
        });
    }

    public async Task<string[]> InstallContent(Profile p,string[] roots,IReadOnlyList<AddonRelease> releases,
        IProgress<string>? progress,CancellationToken ct,string? world=null)
    {
        if (releases.Count is 0 or >32 || releases.Sum(r=>r.Size)>2L<<30) throw new IOException("Invalid add-on selection.");
        var kind=releases[0].Kind;
        if (releases.Any(r=>r.Kind!=kind || r.Game!=p.Game || r.Loader!=p.Loader)) throw new IOException("Select a matching file for this profile.");
        return await StageContent(p,roots,kind,async stage=>
        {
            var list=new List<(string name,bool dependency)>();
            foreach (var release in releases)
            {
                ct.ThrowIfCancellationRequested();
                string name=ContentName(release.Filename,kind);
                var item=External(name,release.Url,release.Size,release.Hash);
                progress?.Report($"Verifying {list.Count+1}/{releases.Count}  •  {name}");
                await Download(item,Path.Combine(stage,name),ct);
                bool pinned=releases.Any(r=>ArrayOf(r.Data,"dependencies").Any(d=>Text(d,"version_id")==release.Id));
                list.Add((name,list.Count>0 && !pinned));
            }
            return list;
        },ct,world);
    }

    public async Task<string[]> ImportContent(Profile p,string[] roots,ContentKind kind,string file,CancellationToken ct,string? world=null)
    {
        var name=ContentName(Path.GetFileName(file),kind);
        return await StageContent(p,roots,kind,async stage=>
        {
            await using var input=File.OpenRead(file);
            if (input.Length is <=0 or >MaxFile) throw new IOException("Choose a file up to 512 MB.");
            await using var output=new FileStream(Path.Combine(stage,name),FileMode.CreateNew,FileAccess.Write);
            await Transfer(input,output,MaxFile,ct);
            return [(name,false)];
        },ct,world);
    }

    private static async Task<string[]> StageContent(Profile p,string[] roots,ContentKind kind,
        Func<string,Task<List<(string name,bool dependency)>>> prepare,CancellationToken ct,string? world)
    {
        ct.ThrowIfCancellationRequested();
        var dest=ContentDirectory(p,kind,world);
        Installer.RequireClosed(p);
        var stage=Path.Combine(p.Folder,".mcoop-content-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            var files=await prepare(stage);
            var verified=files.Select(f=>(f.name,f.dependency,ids:InspectArchive(Path.Combine(stage,f.name),p,kind))).ToList();
            ct.ThrowIfCancellationRequested();
            return Installer.WithInstallerLock(()=>
            {
                var current=Scanner.Scan(roots,ct,only:p).Plans.SingleOrDefault();
                if (current==null || current.Profile!=p || current.SharedFolder)
                    throw new IOException("The instance changed or shares its game directory. Rescan first.");
                Installer.RequireClosed(p);
                using var guard=kind==ContentKind.DataPack?GuardWorld(p,world):null;
                Installer.CheckDirectory(dest);
                var installed=kind==ContentKind.Mod?ExistingIds(p,dest):new HashSet<string>();
                var pending=new List<string>();
                foreach (var f in verified)
                {
                    ct.ThrowIfCancellationRequested();
                    var target=Path.Combine(dest,f.name);
                    if (f.ids.Any(id=>id.ToLowerInvariant() is "dropin" or "e4mc" or "e4mc_minecraft"))
                        throw new IOException("Manage MCo-op from the instance card. Standalone e4mc conflicts with it.");
                    if (File.Exists(target))
                    {
                        if (File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint) ||
                            Payload.Digest(target)!=Payload.Digest(Path.Combine(stage,f.name)))
                            throw new IOException($"{f.name} already exists with different contents. No files replaced.");
                        continue;
                    }
                    if (f.dependency && f.ids.Length!=0 && f.ids.All(installed.Contains)) continue;
                    if (kind==ContentKind.Mod && File.Exists(target+".disabled"))
                        throw new IOException($"Enable the disabled file {f.name} first.");
                    if (f.ids.Any(installed.Contains)) throw new IOException($"An existing mod conflicts with {f.name}. No files replaced.");
                    installed.UnionWith(f.ids);
                    pending.Add(f.name);
                }
                Directory.CreateDirectory(dest);
                var moved=new List<string>();
                try
                {
                    foreach (var name in pending)
                    {
                        ct.ThrowIfCancellationRequested();
                        Installer.CheckDirectory(dest);
                        Installer.RequireClosed(p);
                        File.Move(Path.Combine(stage,name),Path.Combine(dest,name));
                        moved.Add(name);
                    }
                    return moved.ToArray();
                }
                catch
                {
                    foreach (var name in moved) File.Move(Path.Combine(dest,name),Path.Combine(stage,name));
                    throw;
                }
            });
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage,true); }
    }
}
