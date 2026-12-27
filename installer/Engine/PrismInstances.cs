using System.Text.Json;
using System.Text.RegularExpressions;

namespace MCoop;

public sealed record InstanceType(string Game, string Loader, string LoaderVersion, bool Bedrock)
{
    public bool Vanilla => Loader == "Vanilla";
    public string Label => Vanilla ? $"{Game}  •  Vanilla" : $"{Game}  •  {Loader} {LoaderVersion}";
}

public static class PrismInstances
{
    // Pin the supported versions so offline creation never selects a newer, incompatible game.
    public const string VanillaVersion = "26.4.1";
    public static readonly InstanceType Vanilla = new(VanillaVersion, "Vanilla", "", false);
    public static readonly InstanceType[] Modded = Release.All
        .SelectMany(r => r.Loaders.Where(l => l.Key != "Cleanroom")
            .Select(l => new InstanceType(r.Game, l.Key, l.Value, false))).ToArray();
    public static readonly InstanceType Clean = Modded.First(t => t.Game == "26.3" && t.Loader == "NeoForge");
    public static readonly InstanceType Bridge = Clean with { Bedrock = true };

    public static bool Matches(Plan p, string query)
    {
        var f = p.Profile;
        var text = $"{f.Name} {f.Game} {f.Loader} {f.Version} {f.Launcher} {f.Folder} {p.Detail}";
        return query.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsStandalone(Profile p)
    {
        if (p.Loader != "Vanilla" || p.InstanceId == null || p.SetupIssue != null ||
            p.Launcher is not ("Prism Launcher" or "Prism / MultiMC")) return false;
        // Prism may sort or rewrite instance.cfg. Our own library can always play plain vanilla.
        if (IntegratedPrism.Default.Owns(p)) return true;
        var cfg = Path.Combine(p.Folder, "..", "instance.cfg");
        try { return File.Exists(cfg) && File.ReadLines(cfg).Take(10).Contains("MCoopVanilla=true"); }
        catch (Exception e) when (Scanner.Recoverable(e)) { return false; }
    }

    public static (string Name,InstanceType Type)[] CreationPlan(string root,string name,InstanceType[] types)
    {
        if(types.Length==0) throw new IOException("Check at least one Minecraft version and loader.");
        if(types.Distinct().Count()!=types.Length) throw new IOException("Choose each version and loader once.");
        if(string.IsNullOrWhiteSpace(name)) throw new IOException("Choose an instance name.");
        return types.Select(type=>{
            var label=types.Length==1?name:$"{name.Trim()} {type.Game} {type.Loader}";
            return (Destination(root,label).name,type);
        }).ToArray();
    }

    public static string Create(string root, string name, InstanceType type) =>
        CreateAsync(root, name, type, null, CancellationToken.None).GetAwaiter().GetResult();

    internal static (string root,string instances,string target,string name) Destination(string root,string name)
    {
        if (!Path.IsPathFullyQualified(root)) throw new IOException("Choose the Prism Launcher data folder.");
        name = name.Trim();
        if (name.Length is < 1 or > 56 || !Regex.IsMatch(name, @"^[\p{L}\p{N}][\p{L}\p{N} ._()\-]*\z")
            || name.EndsWith('.') || Regex.IsMatch(name, @"(?i)^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|$)"))
            throw new IOException("Use a short instance name starting with a letter or number. Avoid reserved file names.");
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Path.GetFileName(root).Equals("instances", StringComparison.OrdinalIgnoreCase))
            root = Path.GetDirectoryName(root) ?? throw new IOException("Choose a Prism data folder.");
        var instances = Path.Combine(root, "instances");
        var target = Path.Combine(instances, name);
        Installer.CheckDirectory(instances);
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException("That instance already exists. Choose another name.");
        return (root,instances,target,name);
    }

    internal static async Task<string> CreateAsync(string root, string name, InstanceType type,
        Func<string,CancellationToken,Task>? populate, CancellationToken token)
    {
        string instances,target;
        (root,instances,target,name)=Destination(root,name);
        if (populate == null)
        {
            if (type != Vanilla && type != Bridge && !Modded.Contains(type)) throw new IOException("Unsupported game or loader.");
        }
        else if (type.Vanilla || type.Bedrock || !Modded.Any(t => t.Game == type.Game && t.Loader == type.Loader))
            throw new IOException("This pack needs an unsupported game or loader.");
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(instances);
        var staging = Path.Combine(root, ".mcoop-create-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(staging, "instances", name);
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "minecraft"));
            var components = new List<object> { new { uid = "net.minecraft", version = type.Game, important = true } };
            if (!type.Vanilla)
            {
                string uid = type.Loader switch
                {
                    "Fabric" => "net.fabricmc.fabric-loader", "NeoForge" => "net.neoforged",
                    "Forge" => "net.minecraftforge", _ => throw new InvalidOperationException()
                };
                components.Add(new { uid, version = type.LoaderVersion });
            }
            File.WriteAllText(Path.Combine(folder, "mmc-pack.json"),
                JsonSerializer.Serialize(new { formatVersion = 1, components }, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(folder, "instance.cfg"), $"InstanceType=OneSix\nname={name}\niconKey=grass\n" +
                (type.Vanilla ? "MCoopVanilla=true\n" : ""));
            if (populate != null) await populate(folder, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Plan Scan() => Scanner.Scan([folder]).Plans.Single();
            var plan = Scan();
            if (plan.Profile.Loader != type.Loader || plan.Profile.Game != type.Game)
                throw new IOException("Could not verify the new profile.");
            if (!type.Vanilla)
            {
                if (plan.CanInstall) Installer.Install(plan, [folder]);
                else if (plan.State != State.Installed) throw new IOException(plan.Detail);
                plan = Scan();
                if (plan.State != State.Installed) throw new IOException("Could not verify the new mod files.");
                if (type.Bedrock) Installer.SetBedrock(plan, [folder], true);
            }
            Installer.CheckDirectory(instances);
            token.ThrowIfCancellationRequested();
            Directory.Move(folder, target);
            return target;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }
}
