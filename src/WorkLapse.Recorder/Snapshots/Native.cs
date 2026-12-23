using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: DisableRuntimeMarshalling]

namespace WorkLapse.Snapshots;

[StructLayout(LayoutKind.Sequential)]
struct Point { public int X, Y; }

[StructLayout(LayoutKind.Sequential)]
struct Rect { public int Left, Top, Right, Bottom; }

[StructLayout(LayoutKind.Sequential)]
unsafe struct MonitorInfo
{
    public int Size;
    public Rect Bounds, Work;
    public uint Flags;
    public fixed char Device[32];
}

[StructLayout(LayoutKind.Sequential)]
unsafe struct DisplayDevice
{
    public int Size;
    public fixed char Name[32], Text[128];
    public uint Flags;
    public fixed char Id[128], Key[128];
}

[StructLayout(LayoutKind.Sequential)]
struct BitmapInfoHeader
{
    public int Size, Width, Height;
    public short Planes, BitCount;
    public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
}

[StructLayout(LayoutKind.Sequential)]
struct MemoryCounters // PROCESS_MEMORY_COUNTERS_EX2
{
    public int Size, PageFaults;
    public nuint PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool;
    public nuint Pagefile, PeakPagefile, PrivateUsage, PrivateWorkingSet;
    public ulong SharedCommit;
}

static unsafe partial class Native
{
    [LibraryImport("user32")] public static partial int GetCursorPos(out Point p);
    [LibraryImport("user32")] public static partial nint MonitorFromPoint(Point p, uint flags);
    [LibraryImport("user32", EntryPoint = "GetMonitorInfoW")] public static partial int GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [LibraryImport("user32")] public static partial int EnumDisplayMonitors(nint dc, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> callback, nint data);
    [LibraryImport("user32", EntryPoint = "EnumDisplayDevicesW")] public static partial int EnumDisplayDevices(char* adapter, uint index, ref DisplayDevice device, uint flags);
    [LibraryImport("shcore")] public static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32")] public static partial uint GetWindowThreadProcessId(nint window, out uint pid);
    [LibraryImport("user32")] public static partial nint GetDC(nint window);
    [LibraryImport("user32")] public static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint dc, in BitmapInfoHeader info, uint usage, out byte* bits, nint section, uint offset);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint dc, nint obj);
    [LibraryImport("gdi32", SetLastError = true)] public static partial int BitBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, uint rop);
    [LibraryImport("gdi32")] public static partial int GdiFlush();
    [LibraryImport("gdi32")] public static partial int DeleteObject(nint obj);
    [LibraryImport("gdi32")] public static partial int DeleteDC(nint dc);

    [LibraryImport("kernel32")] public static partial nint GetCurrentProcess();
    [LibraryImport("kernel32")] public static partial nint GetCurrentThread();
    [LibraryImport("kernel32", EntryPoint = "K32GetProcessMemoryInfo")] public static partial int GetProcessMemoryInfo(nint process, ref MemoryCounters counters, int size);
    [LibraryImport("kernel32")] public static partial nint OpenProcess(uint access, int inherit, uint pid);
    [LibraryImport("kernel32")] public static partial int CloseHandle(nint handle);
    [LibraryImport("kernel32", EntryPoint = "QueryFullProcessImageNameW")] public static partial int QueryFullProcessImageName(nint process, uint flags, char* name, ref uint length);
    [LibraryImport("kernel32")] public static partial int SetThreadInformation(nint thread, int infoClass, uint* info, int size);

    [LibraryImport("ole32")] public static partial int CoInitializeEx(nint reserved, uint mode);
    [LibraryImport("ole32")] public static partial void CoUninitialize();
    [LibraryImport("ole32")] public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint obj);

    [LibraryImport("dwmapi")] public static partial int DwmFlush();
    [LibraryImport("winmm", EntryPoint = "PlaySoundW")] public static partial int PlaySound(byte* sound, nint module, uint flags);

    [LibraryImport("user32")] public static partial int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);
    [LibraryImport("user32")] public static partial int QueryDisplayConfig(uint flags, ref int paths, byte* pathData, ref int modes, byte* modeData, nint topology);
    [LibraryImport("user32")] public static partial int DisplayConfigGetDeviceInfo(byte* packet);
}
