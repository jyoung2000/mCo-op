using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace MCoop;

public sealed partial class GameInstance
{
    // Only called for the game JVM verified by GameInstance.Find. Never change a desktop display mode.
    public bool TryBorderless()
    {
        try
        {
            if (game.HasExited) return false;
            game.Refresh();
            var window=game.MainWindowHandle;
            if (window==0 || IsIconic(window)) return false;
            var name=new StringBuilder(128);
            GetClassNameW(window,name,name.Capacity);
            if (name.ToString() is not ("GLFW30" or "LWJGL" or "SDL_app")) return false;
            return CoverMonitor(window,game.Id);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return false; }
    }

    internal static bool CoverMonitor(nint window,int pid)
    {
        const int styleIndex=-16, frame=0x00CF0000;
        const uint positionFlags=0x0020|0x0004|0x0010|0x0200; // frame changed, preserve Z order and focus
        if (window==0 || GetWindowThreadProcessId(window,out uint owner)==0 || owner!=pid) return false;
        nint previous=SetThreadDpiAwarenessContext(-4);
        try
        {
            var info=new MonitorInfo { Size=Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfoW(MonitorFromWindow(window,2),ref info)) return false;
            var r=info.Bounds;
            if(IsZoomed(window)) ShowWindow(window,9); // Restore before assigning monitor bounds.
            int original=GetWindowLongW(window,styleIndex);
            if (original==0 || r.Right<=r.Left || r.Bottom<=r.Top) return false;
            if ((original & frame)!=0 && SetWindowLongW(window,styleIndex,original & ~frame)==0) return false;
            if (SetWindowPos(window,0,r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top,positionFlags)) return true;
            if ((original & frame)!=0) SetWindowLongW(window,styleIndex,original);
            return false;
        }
        finally { if(previous!=0) SetThreadDpiAwarenessContext(previous); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Bounds Bounds,WorkArea; public uint Flags; }
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd,int mode);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd,uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(nint monitor,ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd,int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint hwnd,int index,int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
}
