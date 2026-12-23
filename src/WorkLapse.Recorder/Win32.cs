using System.Runtime.InteropServices;

namespace WorkLapse.Recorder;

[StructLayout(LayoutKind.Sequential)]
struct Message { public nint Window; public uint Id; public nuint W; public nint L; public uint Time; public int X, Y; public uint Private; }

[StructLayout(LayoutKind.Sequential)]
unsafe struct WindowClass
{
    public int Size; public uint Style;
    public delegate* unmanaged<nint, uint, nuint, nint, nint> Proc;
    public int ClassExtra, WindowExtra;
    public nint Instance, Icon, Cursor, Background;
    public char* Menu, Name;
    public nint SmallIcon;
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct TrayData
{
    public int Size; public nint Window; public uint Id, Flags, Callback; public nint Icon;
    public fixed char Tip[128];
    public uint State, StateMask;
    public fixed char Info[256];
    public uint Version;
    public fixed char Title[64];
    public uint InfoFlags;
    public Guid Guid;
    public nint BalloonIcon;
}

[StructLayout(LayoutKind.Sequential)]
struct IconInfo { public int IsIcon, X, Y; public nint Mask, Color; }

[StructLayout(LayoutKind.Sequential)]
struct LastInput { public int Size; public uint Time; }

static unsafe partial class Win32
{
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW")] public static partial nint GetModuleHandle(char* name);
    [LibraryImport("user32", EntryPoint = "RegisterClassExW")] public static partial ushort RegisterClass(ref WindowClass c);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint CreateWindow(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint data);
    [LibraryImport("user32", EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint window, uint msg, nuint w, nint l);
    [LibraryImport("user32")] public static partial int DestroyWindow(nint window);
    [LibraryImport("user32", EntryPoint = "PeekMessageW")] public static partial int PeekMessage(out Message m, nint window, uint min, uint max, uint remove);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")] public static partial nint DispatchMessage(in Message m);
    [LibraryImport("user32", EntryPoint = "PostMessageW")] public static partial int PostMessage(nint window, uint msg, nuint w, nint l);
    [LibraryImport("user32")] public static partial uint MsgWaitForMultipleObjectsEx(uint count, nint* handles, uint ms, uint wake, uint flags);
    [LibraryImport("user32", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindow(string cls, string? title);
    [LibraryImport("user32", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterWindowMessage(string name);
    [LibraryImport("user32")] public static partial nuint SetCoalescableTimer(nint window, nuint id, uint ms, nint proc, uint tolerance);
    [LibraryImport("user32")] public static partial int KillTimer(nint window, nuint id);
    [LibraryImport("user32")] public static partial nint SetWinEventHook(uint min, uint max, nint module, delegate* unmanaged<nint, uint, nint, int, int, uint, uint, void> proc, uint pid, uint tid, uint flags);
    [LibraryImport("user32")] public static partial int GetLastInputInfo(ref LastInput info);
    [LibraryImport("kernel32")] public static partial uint GetTickCount();
    [LibraryImport("user32")] public static partial int EnumWindows(delegate* unmanaged<nint, nint, int> proc, nint data);
    [LibraryImport("user32")] public static partial int IsWindowVisible(nint window);
    [LibraryImport("user32")] public static partial int IsIconic(nint window);
    [LibraryImport("user32")] public static partial int GetWindowRect(nint window, out Snapshots.Rect r);
    [LibraryImport("user32")] public static partial nint WindowFromPoint(Snapshots.Point p);
    [LibraryImport("user32")] public static partial nint GetAncestor(nint window, uint flags);
    [LibraryImport("user32")] public static partial nint MonitorFromWindow(nint window, uint flags);
    [LibraryImport("user32", EntryPoint = "GetClassNameW")] public static partial int GetClassName(nint window, char* name, int max);
    [LibraryImport("dwmapi")] public static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);
    [LibraryImport("user32")] public static partial int RegisterHotKey(nint window, int id, uint mods, uint key);
    [LibraryImport("user32")] public static partial int UnregisterHotKey(nint window, int id);
    [LibraryImport("wtsapi32")] public static partial int WTSRegisterSessionNotification(nint window, uint flags);
    [LibraryImport("kernel32")] public static partial int SetProcessWorkingSetSize(nint process, nint min, nint max);
    [LibraryImport("kernel32")] public static partial int SetPriorityClass(nint process, uint priority);
    [LibraryImport("kernel32")] public static partial int SetProcessInformation(nint process, int type, uint* info, int size);

    [LibraryImport("shell32", EntryPoint = "Shell_NotifyIconW")] public static partial int NotifyIcon(uint action, ref TrayData data);
    [LibraryImport("user32")] public static partial nint CreateIconIndirect(in IconInfo info);
    [LibraryImport("gdi32")] public static partial nint CreateBitmap(int w, int h, uint planes, uint bits, void* data);
    [LibraryImport("user32")] public static partial int GetSystemMetrics(int index);
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)] public static partial int AppendMenu(nint menu, uint flags, nuint id, string? text);
    [LibraryImport("user32")] public static partial int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, nint rect);
    [LibraryImport("user32")] public static partial int DestroyMenu(nint menu);
    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint window);
    [LibraryImport("user32")] public static partial int AllowSetForegroundWindow(uint pid);

    /// <summary>Tells Windows this process prefers efficiency over speed (EcoQoS).</summary>
    public static void PreferEfficiency()
    {
        uint* eco = stackalloc uint[3] { 1, 1, 1 }; // version, control mask, state: execution speed
        SetProcessInformation(Snapshots.Native.GetCurrentProcess(), 4 /* ProcessPowerThrottling */, eco, 12);
    }
}
