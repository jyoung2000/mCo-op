using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed record Payload(string Name, string Source, string Hash, long DownloadSize = 0)
{
    internal Stream Open()
    {
        var assembly=typeof(Payload).Assembly;
        if(assembly.GetManifestResourceStream(Name) is {} file) return file;
        if(Name!="MCo-op-Bedrock-26.3-win-x64.zip" || assembly.GetManifestResourceStream("Bedrock.delta") is not {} delta)
            throw new IOException($"Installer is missing {Name}. Download a fresh installer.");
        // BedrockHost verifies the SHA-256 of this entire reconstructed ZIP before extracting anything.
        using var reader=new BinaryReader(delta);
        if(reader.ReadUInt32()!=0x31444542) throw new InvalidDataException("Invalid Bedrock package.");
        int size=reader.ReadInt32();
        if(size<=0 || size>256<<20) throw new InvalidDataException("Invalid Bedrock package size.");
        var bytes=new byte[size];
        int cursor=0;
        while(cursor<size)
        {
            int length=reader.ReadInt32();
            if(length==0 || Math.Abs((long)length)>size-cursor) throw new InvalidDataException("Invalid Bedrock block.");
            if(length>0) delta.ReadExactly(bytes,cursor,length);
            else
            {
                length=-length;
                int offset=reader.ReadInt32();
                if(offset<0 || offset>cursor-length) throw new InvalidDataException("Invalid Bedrock reference.");
                Buffer.BlockCopy(bytes,offset,bytes,cursor,length);
            }
            cursor+=length;
        }
        return new MemoryStream(bytes,writable:false);
    }

    internal static string Digest(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal bool Matches(string path) => Hash.Equals(Digest(path), StringComparison.OrdinalIgnoreCase);
}

public sealed record Release(string Game, int Java, Dictionary<string, string> Loaders, Payload Mod, Payload? Api)
{
    public static IReadOnlyList<Release> All { get; } = Load();

    private static Release[] Load()
    {
        using var stream = typeof(Release).Assembly.GetManifestResourceStream("catalog.json")!;
        return JsonSerializer.Deserialize<Release[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    public Version Version => Version.Parse(Mod.Source[1..].Split('-')[0]);

    public static Release? For(Profile p, UpdateCatalog? catalog = null) =>
        (catalog?.Mods ?? All).FirstOrDefault(r => r.Game == p.Game && r.Loaders.ContainsKey(p.Loader));

    internal bool Accepts(Profile p)
    {
        var min = Loaders[p.Loader];
        if (p.Loader == "Cleanroom") return p.Version == min;
        if (!Version.TryParse(p.Version, out var have) || !Version.TryParse(min, out var need)) return false;
        return SameSeries(p.Loader, have, need) && have >= need;
    }

    internal static bool SameSeries(string loader, Version have, Version need) => loader switch
    {
        "Forge" => have.Major == need.Major && (need.Major != 14 || have.Minor == need.Minor),
        "NeoForge" => have.Major == need.Major && have.Minor == need.Minor,
        _ => true
    };
}

public sealed record Profile(string Launcher, string Name, string Folder, string Game, string Loader, string Version,
                             string? InstanceId = null)
{
    public string? SetupIssue { get; init; }
    public string Mods => Path.Combine(Folder, "mods");
    internal static string LoaderName(string value) => value.ToLowerInvariant() switch
    {
        "neoforge" or "net.neoforged" or "net.neoforged.neoforge" => "NeoForge",
        "forge" or "net.minecraftforge" => "Forge",
        "fabric" or "fabric-loader" or "net.fabricmc.fabric-loader" => "Fabric",
        "cleanroom" or "com.cleanroommc" or "com.cleanroommc.cleanroom" => "Cleanroom",
        "quilt" or "org.quiltmc.quilt-loader" => "Quilt",
        _ => "Vanilla"
    };

    internal static string NormalizeVersion(string value, string game)
    {
        value = Regex.Replace(value, @"^(?:(?:neo)?forge|fabric(?:-loader)?|cleanroom)-", "", RegexOptions.IgnoreCase);
        if (value.StartsWith(game + "-", StringComparison.Ordinal)) value = value[(game.Length + 1)..];
        if (value.EndsWith("-" + game, StringComparison.Ordinal)) value = value[..^(game.Length + 1)];
        return value;
    }
}

public enum State { Update, Ready, Installed, Different, Blocked, Standalone }

public sealed record InstalledJar(string Path, string Hash);

public sealed record Plan(Profile Profile, State State, string Detail, Payload[] Files, bool HasMod)
{
    public bool CanInstall => State is State.Ready or State.Different or State.Update;
    public bool SharedFolder { get; init; }
    public bool CanLaunch { get; init; }
    public bool NeedsRepair { get; init; }
    public bool CanAutoRepair => NeedsRepair && CanInstall && Removable != null;
    public InstalledJar? Removable { get; init; }
    public InstalledJar? Replacement => State is State.Different or State.Update ? Removable : null;
    public string? Previous => Replacement?.Path;
    public string? PreviousHash => Replacement?.Hash;
    public bool CanUpdate => State == State.Update;
    public bool SameVersionBuild { get; init; }
    public bool IsNewInstall => State == State.Ready && !HasMod;
    public bool Incompatible => State != State.Standalone && (Profile.SetupIssue != null || Release.For(Profile)?.Accepts(Profile) != true);
    public string Action => State switch
    {
        State.Different or State.Update when NeedsRepair => "Repair",
        State.Update => "Update",
        State.Installed => "Installed",
        State.Different => "Replace…",
        State.Blocked when Incompatible => "Incompatible",
        State.Blocked => "Needs setup",
        _ when Files.Length == 1 && Files[0].Name.StartsWith("fabric-api") => "Add API",
        _ => "Install"
    };
}
