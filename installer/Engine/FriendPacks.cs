using System.Text.RegularExpressions;

namespace MCoop;

public sealed partial class PackCatalog
{
    // Resolve through a known catalog. Never follow a URL supplied by a friend.
    internal async Task<PackBuild> FriendBuild(Activity activity, CancellationToken token)
    {
        var source = activity.Release ?? throw new IOException("No published pack metadata.");
        if (!Regex.IsMatch(source.Project, @"\A[A-Za-z0-9_-]{1,32}\z") || string.IsNullOrWhiteSpace(source.Version))
            throw new IOException("Invalid modpack details.");
        var url = source.Provider switch {
            MR => $"https://modrinth.com/modpack/{source.Project}",
            Curse => $"curseforge://install?addonId={source.Project}",
            Ftb => $"https://www.feed-the-beast.com/modpacks/{source.Project}",
            Technic => $"https://www.technicpack.net/modpack/{source.Project}",
            _ => throw new IOException("Unknown pack provider.")
        };
        var pack = await ResolveLink(url,token);
        if (pack.Id != source.Project || pack.Source != source.Provider)
            throw new IOException("The project changed. Download the host mods instead.");
        var matches = (await Versions(pack,token)).Where(b => b.Game == activity.Game &&
            b.Loader.Equals(activity.Loader,StringComparison.OrdinalIgnoreCase) && b.Name == source.Version).ToArray();
        if (matches.Length != 1)
            throw new IOException("Cannot identify one matching release. Use Download mods & join while the host is sharing.");
        return matches[0];
    }

    public async Task<string> InstallFriendPack(Activity activity,string library,IProgress<string> status,CancellationToken token)
    {
        var build = await FriendBuild(activity,token);
        string title = Regex.Replace(build.Pack.Name, @"[^\p{L}\p{N} _-]", "").Trim();
        if (title.Length > 34) title = title[..34];
        string prefix = "Pack " + (title.Length == 0 ? build.Pack.Id : title);
        string name = prefix;
        for (int i=2;Directory.Exists(Path.Combine(library,"instances",name));i++) name = $"{prefix} ({i})";
        return await Install(build,library,name,status,token);
    }
}
