using System.Runtime.InteropServices;
using WorkLapse.Core;
using WorkLapse.Snapshots;

namespace WorkLapse.Recorder;

/// <summary>Questions about other programs' windows. Only reads; nothing is injected.</summary>
static unsafe class Desktop
{
    static readonly List<nint> found = [];

    [UnmanagedCallersOnly]
    static int OnWindow(nint window, nint data) { found.Add(window); return 1; }

    public static uint ProcessOf(nint window)
    {
        Native.GetWindowThreadProcessId(window, out uint pid);
        return pid;
    }

    public static string? ExeName(uint pid)
    {
        nint process = pid == 0 ? 0 : Native.OpenProcess(0x1000 /* query limited information */, 0, pid);
        if (process == 0) return null;
        char* name = stackalloc char[1024];
        uint length = 1024;
        int ok = Native.QueryFullProcessImageName(process, 0, name, ref length);
        Native.CloseHandle(process);
        return ok == 0 ? null : Path.GetFileName(new string(name, 0, (int)length));
    }

    /// <summary>The app's normal visible windows, front to back.</summary>
    public static List<AppWindow> WindowsOf(AppEntry app, nint front)
    {
        found.Clear();
        Win32.EnumWindows(&OnWindow, 0);
        Native.GetCursorPos(out Point cursor);
        nint under = Win32.GetAncestor(Win32.WindowFromPoint(cursor), 2 /* root */);
        var isApp = new Dictionary<uint, bool>();
        var result = new List<AppWindow>();
        foreach (nint w in found)
        {
            if (Win32.IsWindowVisible(w) == 0 || Win32.IsIconic(w) != 0) continue;
            uint pid = ProcessOf(w);
            if (!isApp.TryGetValue(pid, out bool match)) isApp[pid] = match = ExeName(pid) is { } exe && AppPresets.IsMatch(app, exe);
            if (!match) continue;
            if (Win32.DwmGetWindowAttribute(w, 14 /* cloaked */, out int cloaked, 4) == 0 && cloaked != 0) continue;
            if (Win32.GetWindowRect(w, out Rect r) == 0) continue;
            nint monitor = Win32.MonitorFromWindow(w, 2 /* nearest */);
            Rect m = MonitorBounds(monitor);
            long visible = Math.Max(0L, Math.Min(r.Right, m.Right) - Math.Max(r.Left, m.Left)) * Math.Max(0, Math.Min(r.Bottom, m.Bottom) - Math.Max(r.Top, m.Top));
            long whole = Math.Max(1L, (long)(m.Right - m.Left) * (m.Bottom - m.Top));
            if (visible > 0) result.Add(new AppWindow(w, monitor, (double)visible / whole, visible, w == under, w == front));
        }
        return result;
    }

    static Rect MonitorBounds(nint monitor)
    {
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        Native.GetMonitorInfo(monitor, ref info);
        return info.Bounds;
    }

    public static bool IsFullScreen(nint window)
    {
        if (window == 0 || Win32.GetWindowRect(window, out Rect r) == 0) return false;
        char* name = stackalloc char[64];
        string cls = new(name, 0, Win32.GetClassName(window, name, 64));
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") return false; // the desktop itself, Alt+Tab, Start
        Rect m = MonitorBounds(Win32.MonitorFromWindow(window, 2));
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public static TimeSpan IdleFor()
    {
        var info = new LastInput { Size = sizeof(LastInput) };
        return Win32.GetLastInputInfo(ref info) == 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(Win32.GetTickCount() - info.Time);
    }
}

/// <summary>Letters A, B, C... tied to physical monitors, kept in a small text file of their own.</summary>
sealed class MonitorLetters
{
    readonly Dictionary<string, char> letters = [];

    public MonitorLetters()
    {
        try
        {
            foreach (string line in File.ReadAllLines(AppPaths.MonitorsFile))
                if (line.Length > 2 && char.IsAsciiLetterUpper(line[0]) && line[1] == '\t') letters[line[2..]] = line[0];
        }
        catch (IOException) { } // first run
    }

    public char For(Screen screen)
    {
        if (letters.TryGetValue(screen.PhysicalId, out char known)) return known;
        char next = 'A';
        while (next < 'Z' && letters.ContainsValue(next)) next++;
        letters[screen.PhysicalId] = next;
        try { File.WriteAllLines(AppPaths.MonitorsFile, letters.OrderBy(l => l.Value).Select(l => $"{l.Value}\t{l.Key}")); }
        catch (IOException) { } // the letter still holds until restart
        return next;
    }
}
