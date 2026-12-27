using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed partial class PackCatalog
{
    // Java's data pack version, not the resource pack format or the save data version.
    internal static (int Major,int Minor) DataFormat(string game) => game switch
    {
        "1.13" or "1.13.1" or "1.13.2" or "1.14" or "1.14.1" or "1.14.2" or "1.14.3" or "1.14.4" => (4,0),
        "1.15" or "1.15.1" or "1.15.2" or "1.16" or "1.16.1" => (5,0),
        "1.16.2" or "1.16.3" or "1.16.4" or "1.16.5" => (6,0),
        "1.17" or "1.17.1" => (7,0),
        "1.18" or "1.18.1" => (8,0),
        "1.18.2" => (9,0),
        "1.19" or "1.19.1" or "1.19.2" or "1.19.3" => (10,0),
        "1.19.4" => (12,0),
        "1.20" or "1.20.1" => (15,0),
        "1.20.2" => (18,0),
        "1.20.3" or "1.20.4" => (26,0),
        "1.20.5" or "1.20.6" => (41,0),
        "1.21" or "1.21.1" => (48,0),
        "1.21.2" or "1.21.3" => (57,0),
        "1.21.4" => (61,0),
        "1.21.5" => (71,0),
        "1.21.6" => (80,0),
        "1.21.7" or "1.21.8" => (81,0),
        "1.21.9" or "1.21.10" => (88,0),
        "1.21.11" => (94,1),
        "26.1" or "26.1.1" or "26.1.2" => (101,1),
        "26.2" => (107,1),
        "26.3" => (121,0),
        "26.4" or "26.4.1" => (129,0),
        _ => default
    };

    public static bool SupportsDataPacks(Profile p) => DataFormat(p.Game).Major!=0;

    public static string[] Worlds(Profile p)
    {
        if(!SupportsDataPacks(p)) return [];
        var saves=Path.Combine(p.Folder,"saves");
        Installer.CheckDirectory(saves);
        if(!Directory.Exists(saves)) return [];
        return Directory.EnumerateDirectories(saves).Where(folder=>{
            var level=new FileInfo(Path.Combine(folder,"level.dat"));
            return new DirectoryInfo(folder).LinkTarget==null && level.Exists && level.LinkTarget==null;
        }).Select(folder=>Path.GetFileName(folder)).Order(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string WorldFolder(Profile p,string? world)
    {
        if(!SupportsDataPacks(p)) throw new IOException("Data packs require a supported Minecraft Java version from 1.13 onward.");
        if(string.IsNullOrWhiteSpace(world) || world is "." or ".." || world!=Path.GetFileName(world)
            || world.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || world.TrimEnd(' ','.')!=world)
            throw new IOException("Choose a saved world first.");
        var folder=Path.Combine(p.Folder,"saves",world);
        Installer.CheckDirectory(folder);
        var level=new FileInfo(Path.Combine(folder,"level.dat"));
        if(!level.Exists || level.LinkTarget!=null) throw new IOException("The selected world is no longer available.");
        return folder;
    }

    private static FileStream? GuardWorld(Profile p,string? world)
    {
        var path=Path.Combine(WorldFolder(p,world),"session.lock");
        if(new FileInfo(path).LinkTarget!=null) throw new IOException("Linked world lock.");
        if(!File.Exists(path)) return null;
        try { return File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None); }
        catch(IOException ex) { throw new IOException("Close the selected world before installing data packs.",ex); }
    }

    private static void InspectDataPack(ZipArchive zip,Profile p)
    {
        var target=DataFormat(p.Game);
        if(target.Major==0 || !zip.Entries.Any(e=>Regex.IsMatch(e.FullName,@"^data/[a-z0-9_.-]+/[^/]+/.+\.(json|mcfunction|nbt|snbt)$")))
            throw new IOException("Choose a Java data pack ZIP with data/<namespace>/ at its root.");
        var meta=zip.GetEntry("pack.mcmeta") ?? throw new IOException("Missing pack.mcmeta at the root of the data pack.");
        using var doc=JsonDocument.Parse(Installer.Metadata(meta));
        if(doc.RootElement.ValueKind!=JsonValueKind.Object || !doc.RootElement.TryGetProperty("pack",out var pack) || pack.ValueKind!=JsonValueKind.Object)
            throw new IOException("Missing data pack metadata.");
        static int Number(JsonElement e) => e.ValueKind==JsonValueKind.Number && e.TryGetInt32(out int n) && n>=0
            ? n : throw new IOException("Invalid data pack format.");
        static (int,int) Bound(JsonElement e,bool upper)
        {
            if(e.ValueKind!=JsonValueKind.Array) return (Number(e),upper?int.MaxValue:0);
            if(e.GetArrayLength() is <1 or >2) throw new IOException("Invalid data pack version range.");
            return (Number(e[0]),e.GetArrayLength()==2?Number(e[1]):upper?int.MaxValue:0);
        }
        bool matches;
        if(target.Major>=88)
        {
            matches=pack.TryGetProperty("min_format",out var min) && pack.TryGetProperty("max_format",out var max)
                && target.CompareTo(Bound(min,false))>=0 && target.CompareTo(Bound(max,true))<=0;
        }
        else
        {
            if(!pack.TryGetProperty("pack_format",out var format)) throw new IOException("Missing pack_format.");
            int low=Number(format), high=low;
            if(target.Major>=18 && pack.TryGetProperty("supported_formats",out var range))
            {
                (low,high)=range.ValueKind switch {
                    JsonValueKind.Array when range.GetArrayLength()==2 => (Number(range[0]),Number(range[1])),
                    JsonValueKind.Object => (Number(range.GetProperty("min_inclusive")),Number(range.GetProperty("max_inclusive"))),
                    _ => (Number(range),Number(range))
                };
            }
            matches=low<=target.Major && target.Major<=high;
        }
        if(!matches) throw new IOException($"This ZIP does not declare support for Minecraft {p.Game} (data format {target.Major}.{target.Minor}). Choose another release.");
    }
}
