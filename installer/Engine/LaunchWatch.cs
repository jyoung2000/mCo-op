namespace MCoop;

public enum LaunchState { Waiting, Starting, MenuReady, Crashed }

// A launcher process can exit long before the game opens. Watch only this
// profile's new log output, without opening any saves or reading account data.
public sealed class LaunchWatch
{
    private const string Marker = "MCo-op: Co-op Worlds button ready";
    private readonly string log, crashes;
    private readonly DateTime started = DateTime.UtcNow;
    private DateTime created;
    private long offset;
    private bool activity;

    public LaunchWatch(Profile profile)
    {
        log = Path.Combine(profile.Folder, "logs", "latest.log");
        crashes = Path.Combine(profile.Folder, "crash-reports");
        var file = new FileInfo(log);
        if (!file.Exists) return;
        created = file.CreationTimeUtc;
        offset = file.Length;
    }

    public LaunchState Poll()
    {
        try
        {
            if (Directory.Exists(crashes) && Directory.EnumerateFiles(crashes, "crash-*-client.txt")
                .Any(p => File.GetLastWriteTimeUtc(p) >= started)) return LaunchState.Crashed;
            var file = new FileInfo(log);
            // Windows can defer a live writer's last-write timestamp until close.
            if (file.Exists)
            {
                // On Unix the creation timestamp can change on append, replaying stale lines.
                if ((OperatingSystem.IsWindows() && file.CreationTimeUtc != created) || file.Length < offset)
                {
                    created = file.CreationTimeUtc;
                    offset = 0;
                }
                if (file.Length > offset)
                {
                    activity = true;
                    using var input = File.Open(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    input.Position = Math.Max(offset, file.Length - 524288);
                    using var reader = new StreamReader(input);
                    while (reader.ReadLine() is {} line)
                    {
                        if (line.EndsWith(Marker, StringComparison.Ordinal) && !line.Contains("[CHAT]", StringComparison.Ordinal))
                            return LaunchState.MenuReady;
                        if (line.Contains("Game crashed! Crash report saved to:", StringComparison.Ordinal))
                            return LaunchState.Crashed;
                    }
                    // Keep any incomplete last line for the next poll.
                    offset = Math.Max(offset, file.Length - 256);
                }
            }
        }
        catch (Exception ex) when (Scanner.Recoverable(ex)) { /* Game may be rotating the log. */ }
        return activity ? LaunchState.Starting : LaunchState.Waiting;
    }
}
