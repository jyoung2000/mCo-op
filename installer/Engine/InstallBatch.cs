namespace MCoop;

public sealed record InstallOutcome(Plan Before, Plan? After, string? Backup, string? Error);

public static class InstallBatch
{
    // Only act on a recognized, unambiguous MCo-op installation. In particular,
    // empty profiles (including intentional removals) never opt in to installation.
    public static Plan[] Repairs(IEnumerable<Plan> plans) =>
        plans.Where(p => p.CanAutoRepair).DistinctBy(p => p.Profile.Mods, StringComparer.OrdinalIgnoreCase).ToArray();

    // Apply the same rules to MCo-op and third-party instances. Never reactivate
    // an explicitly removed or disabled mod or replace a different build here.
    public static bool FirstInstallEligible(Plan plan)
    {
        var p=plan.Profile;
        if (!plan.IsNewInstall || p.Loader=="Vanilla" || p.SetupIssue!=null ||
            Directory.Exists(Path.Combine(p.Folder,"MCo-op backups"))) return false;
        try
        {
            foreach (string dir in p.Game=="1.12.2" ? new[]{p.Mods,Path.Combine(p.Mods,p.Game)} : new[]{p.Mods})
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string path in Directory.EnumerateFiles(dir))
                {
                    string name=Path.GetFileName(path);
                    if ((name.StartsWith("MCo-op",StringComparison.OrdinalIgnoreCase) ||
                         name.StartsWith("dropin",StringComparison.OrdinalIgnoreCase)) &&
                        (name.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase) ||
                         name.EndsWith(".old",StringComparison.OrdinalIgnoreCase) ||
                         name.EndsWith(".off",StringComparison.OrdinalIgnoreCase))) return false;
                }
            }
            return true;
        }
        catch (Exception ex) when (Scanner.Recoverable(ex)) { return false; }
    }

    public static Plan[] Automatic(IEnumerable<Plan> plans,bool firstInstall) =>
        plans.Where(p=>p.CanAutoRepair || (firstInstall && FirstInstallEligible(p) && !Installer.InUse(p.Profile)))
            .DistinctBy(p=>p.Profile.Mods,StringComparer.OrdinalIgnoreCase).ToArray();

    // Different launcher entries can point at one mods directory. Write to each directory once.
    public static Plan[] Targets(IEnumerable<Plan> plans, bool update, bool includeOther = false) =>
        plans.Where(p => !p.NeedsRepair && (update ? p.CanUpdate || (includeOther && p.SameVersionBuild) : p.IsNewInstall))
            .DistinctBy(p => p.Profile.Mods, StringComparer.OrdinalIgnoreCase).ToArray();

    public static async Task<List<InstallOutcome>> RunAsync(IReadOnlyList<Plan> plans, string[] roots,
        UpdateCatalog catalog, GitHubUpdates github, IProgress<string>? progress = null)
    {
        var outcomes = new List<InstallOutcome>();
        var downloads = new Dictionary<Payload, Task<byte[]>>();
        foreach (var plan in plans)
        {
            string? backup = null;
            Plan? after = null;
            string? issue = null;
            try
            {
                Installer.RequireClosed(plan.Profile);
                var release = Release.For(plan.Profile, catalog) ?? throw new IOException("The release is no longer available.");
                byte[]? bytes = null;
                if (release.Mod.DownloadSize > 0 && plan.Files.Contains(release.Mod))
                {
                    if (!downloads.TryGetValue(release.Mod, out var download))
                    {
                        progress?.Report($"Downloading and checking {release.Mod.Name}…");
                        download = github.DownloadModAsync(release, CancellationToken.None);
                        downloads.Add(release.Mod, download);
                    }
                    bytes = await download;
                }
                progress?.Report($"Checking {outcomes.Count + 1}/{plans.Count} • {plan.Profile.Name}");
                backup = Installer.Install(plan, roots, catalog, bytes);
                after = Scanner.Scan(roots, only: plan.Profile, catalog: catalog).Plans.SingleOrDefault();
                if (after?.State != State.Installed && !(plan.NeedsRepair && after?.CanLaunch == true && plan.Previous == null))
                    issue = after?.Detail ?? "Profile changed. Rescan to verify the installation.";
            }
            catch (Exception ex) when (Scanner.Recoverable(ex) || ex is HttpRequestException or OperationCanceledException)
            {
                issue = ex.Message;
            }
            outcomes.Add(new(plan, after, backup, issue));
        }
        return outcomes;
    }
}
