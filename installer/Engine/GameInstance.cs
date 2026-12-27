using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MCoop;

// The launcher may exit, open a second launcher, or reuse an existing process.
// Only attach to the new game JVM that owns this profile's active log.
public sealed partial class GameInstance : IDisposable
{
    private readonly Process game;
    private GameInstance(Process game) => this.game = game;
    public int Id => game.Id;
    public bool Exited => game.HasExited;
    public bool RequestClose()
    {
        if (Exited) return false;
        game.Refresh();
        return !Exited && game.CloseMainWindow();
    }

    // A caller must explicitly confirm this action for this same, retained process.
    public void ForceQuit()
    {
        if (!Exited) game.Kill(entireProcessTree: false);
    }
    public void Dispose() => game.Dispose();

    internal readonly record struct Candidate(int Id, long Created, string Image, int Session, bool GameWindow);
    internal static Candidate? Match(IEnumerable<Candidate> owners, long requested, int session, bool menu)
    {
        var candidates = owners.Where(o => o.Session == session &&
            (o.Image.Equals("javaw", StringComparison.OrdinalIgnoreCase) ||
             o.Image.Equals("java", StringComparison.OrdinalIgnoreCase))).DistinctBy(o => o.Id).ToArray();
        if (candidates.Length != 1) return null;
        var game = candidates[0];
        return game.Created >= requested && (menu || game.GameWindow) ? game : null;
    }

    public static GameInstance? Find(Profile profile, long requested, bool menu)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var folder = Path.Combine(profile.Folder, "logs");
        var log = Path.Combine(folder, "latest.log");
        if (!File.Exists(log)) return null;
        try
        {
            Installer.CheckDirectory(folder);
            if (File.GetAttributes(log).HasFlag(FileAttributes.ReparsePoint)) return null;
            using var self = Process.GetCurrentProcess();
            var owners = new List<Candidate>();
            foreach (var owner in Owners(log))
            {
                try
                {
                    using var p = Process.GetProcessById(owner.Id);
                    if (p.StartTime.ToFileTimeUtc() != owner.Start) continue;
                    owners.Add(new(p.Id, owner.Start, p.ProcessName, p.SessionId, HasGameWindow(p)));
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
                {
                    // A disappearing or inaccessible owner must never become a target.
                    return null;
                }
            }
            if (Match(owners, requested, self.SessionId, menu) is not {} match) return null;
            var found = Process.GetProcessById(match.Id);
            try
            {
                // Pin the actual process until exit, including while a confirmation dialog is open.
                _ = found.SafeHandle;
                if (!found.HasExited && found.StartTime.ToFileTimeUtc() == match.Created)
                    return new GameInstance(found);
            }
            catch { found.Dispose(); throw; }
            found.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception
            or ArgumentException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException) { }
        return null;
    }

    private static bool HasGameWindow(Process p)
    {
        if (p.MainWindowHandle == IntPtr.Zero) return false;
        var name = new StringBuilder(128);
        GetClassNameW(p.MainWindowHandle, name, name.Capacity);
        return name.ToString() is "GLFW30" or "LWJGL" or "SDL_app"
            || p.MainWindowTitle.StartsWith("Minecraft ", StringComparison.OrdinalIgnoreCase);
    }

    // Restart Manager supplies a PID and its original Windows FILETIME for each file owner.
    // No command lines, account data, process-tree termination or RM shutdown operation.
    private static Owner[] Owners(string log)
    {
        if (RmStartSession(out uint handle, 0, new StringBuilder(33)) != 0) return [];
        try
        {
            if (RmRegisterResources(handle, 1, [log], 0, IntPtr.Zero, 0, IntPtr.Zero) != 0) return [];
            var owners = new Owner[32];
            uint count = (uint)owners.Length;
            if (RmGetList(handle, out _, ref count, owners, out _) != 0 || count > owners.Length) return [];
            return owners[..(int)count];
        }
        finally { RmEndSession(handle); }
    }

    // RM_PROCESS_INFO contains RM_UNIQUE_PROCESS (4-byte PID and 8-byte FILETIME),
    // 256 + 64 UTF-16 characters and four 32-bit fields.
    [StructLayout(LayoutKind.Sequential, Pack = 4, Size = 12 + (256 + 64) * 2 + 16)]
    private struct Owner { public int Id; public long Start; }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RmStartSession(out uint handle, uint flags, StringBuilder key);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RmRegisterResources(uint handle, uint count, string[] files, uint applications,
        IntPtr list, uint services, IntPtr serviceList);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint handle, out uint needed, ref uint count, [Out] Owner[] owners, out uint reasons);
    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int capacity);
}
