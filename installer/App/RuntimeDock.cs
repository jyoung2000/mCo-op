using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace MCoop;

// Embed only windows belonging to the exact portable runtime processes we started.
// Microsoft authorization stays in the system browser. Never inspect control contents.
internal sealed class RuntimeDock : HwndHost
{
    private const int StyleIndex = -16, Child = 0x40000000, Visible = 0x10000000, Caption = 0xc00000;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Dictionary<int, (Process process, nint hook)> managed = [];
    private readonly List<(nint handle, int pid)> windows = [];
    private readonly WinEvent onShow;
    internal Action? PaneEmpty;
    internal Action? WindowShown;
    internal Action? AttachFailed;
    private nint slot;
    private bool stopped;

    public RuntimeDock()
    {
        onShow = (_, _, h, obj, child, _, _) =>
        {
            if (!stopped && obj == 0 && child == 0 && h != 0)
                Dispatcher.BeginInvoke(DispatcherPriority.Send, () => Attach(h));
        };
        timer.Tick += (_,_) => UpdateWindows();
        SizeChanged += (_,_) => Fit();
    }

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        slot = CreateWindowExW(0, "STATIC", "", Child | Visible | 0x6000000, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        return new HandleRef(this, slot);
    }

    internal void Watch(Process child)
    {
        if (managed.ContainsKey(child.Id) || child.HasExited) return;
        var pin = Process.GetProcessById(child.Id);
        try
        {
            _ = pin.SafeHandle;
            if (child.HasExited || pin.HasExited || child.StartTime != pin.StartTime) { pin.Dispose(); return; }
            var hook = SetWinEventHook(0x8002, 0x8002, 0, onShow, (uint)pin.Id, 0, 0);
            managed.Add(pin.Id, (pin, hook));
            timer.Start();
            UpdateWindows();
        }
        catch { pin.Dispose(); throw; }
    }

    private static int ProcessOf(nint h)
    {
        GetWindowThreadProcessId(h, out int pid);
        return pid;
    }

    private void Attach(nint h)
    {
        if (stopped || slot == 0 || !managed.TryGetValue(ProcessOf(h), out var item) || item.process.HasExited) return;
        var style = GetWindowLongW(h, StyleIndex);
        // Leave transient menus, tray helpers, tooltips and graphics surfaces alone.
        if ((style & (Visible | Caption | Child)) != (Visible | Caption)) return;
        int chrome = Caption | 0x40000 | 0x30000 | 0x80000 | unchecked((int)0x80000000);
        SetWindowLongW(h, StyleIndex, (style & ~chrome) | Child);
        SetParent(h, slot);
        if (GetParent(h) != slot)
        {
            SetWindowLongW(h, StyleIndex, style);
            AttachFailed?.Invoke();
            return;
        }
        windows.RemoveAll(w => w.handle == h);
        windows.Add((h, item.process.Id));
        WindowShown?.Invoke();
        Fit();
    }

    private void UpdateWindows()
    {
        if (stopped) return;
        foreach (var (id, item) in managed.ToArray())
        {
            if (!item.process.HasExited) continue;
            if (item.hook != 0) UnhookWinEvent(item.hook);
            item.process.Dispose();
            managed.Remove(id);
        }
        if (managed.Count != 0) EnumWindows((h, _) => { Attach(h); return true; }, 0);
        else timer.Stop();
        bool had = windows.Count > 0;
        windows.RemoveAll(w => !managed.ContainsKey(w.pid) || GetParent(w.handle) != slot || ProcessOf(w.handle) != w.pid);
        if (had && windows.Count == 0) PaneEmpty?.Invoke();
    }

    private void Fit()
    {
        if (slot == 0 || !GetClientRect(slot, out var size) || size.Right <= 1 || size.Bottom <= 1) return;
        foreach (var (h, pid) in windows)
            if (GetParent(h) == slot && ProcessOf(h) == pid)
                SetWindowPos(h, 0, 0, 0, size.Right, size.Bottom, 0x0030 | 0x4000);
    }

    internal bool HasWindow => windows.Any(w => (GetWindowLongW(w.handle, StyleIndex) & Visible) != 0 && GetParent(w.handle) == slot);
    internal void CloseCurrent()
    {
        foreach (var (h, pid) in windows.AsEnumerable().Reverse())
            if (GetParent(h) == slot && ProcessOf(h) == pid && (GetWindowLongW(h, StyleIndex) & Visible) != 0)
            {
                PostMessageW(h, 0x10, 0, 0);
                break;
            }
    }
    protected override void DestroyWindowCore(HandleRef handle)
    {
        stopped = true;
        timer.Stop();
        foreach (var item in managed.Values)
        {
            if (item.hook != 0) UnhookWinEvent(item.hook);
            item.process.Dispose();
        }
        foreach (var (h,pid) in windows.AsEnumerable().Reverse())
            if (GetParent(h) == slot && ProcessOf(h) == pid) PostMessageW(h, 0x10, 0, 0);
        managed.Clear();
        windows.Clear();
        DestroyWindow(handle.Handle);
        slot = 0;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
    private delegate bool Enumerator(nint h, nint param);
    private delegate void WinEvent(nint hook, uint kind, nint hwnd, int obj, int child, uint tid, uint ms);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Enumerator callback, nint data);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module, WinEvent callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)] private static extern nint CreateWindowExW(int extended,string cls,string name,int style,int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint h);
    [DllImport("user32.dll")] private static extern nint SetParent(nint h,nint parent);
    [DllImport("user32.dll")] private static extern nint GetParent(nint h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint h,out Box box);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint h,int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint h,int index,int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,int flags);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint h,uint msg,nint wp,nint lp);
}
