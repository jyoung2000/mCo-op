namespace MCoop;

public sealed record InstallOutcome(Plan Before, Plan? After, string? Backup, string? Error);

public static class InstallBatch
{
    // Only act on a recognized, unambiguous MCo-op installation. In particular,
    // empty profiles (including intentional removals) never opt in to installation.
    public static Plan[] Repairs(IEnumerable<Plan> plans) =>
        plans.Where(p => p.CanAutoRepair).DistinctBy(p => p.Profile.Mods, StringComparer.OrdinalIgnoreCase).ToArray();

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
