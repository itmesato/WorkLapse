using System.Runtime.InteropServices;

namespace WorkLapse.Snapshots;

sealed record Screen(nint Handle, char Letter, string Device, Rect Bounds, bool Primary, string PhysicalId)
{
    public int Width => Bounds.Right - Bounds.Left;
    public int Height => Bounds.Bottom - Bounds.Top;
}

static unsafe class Screens
{
    static readonly List<nint> found = [];

    [UnmanagedCallersOnly]
    static int OnMonitor(nint monitor, nint dc, nint rect, nint data) { found.Add(monitor); return 1; }

    public static List<Screen> All()
    {
        found.Clear();
        Native.EnumDisplayMonitors(0, 0, &OnMonitor, 0);
        var result = new List<Screen>();
        foreach (nint handle in found)
        {
            var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
            if (Native.GetMonitorInfo(handle, ref info) == 0) continue;
            // Letters follow Windows' order here. The Recorder will tie them to the physical monitor.
            result.Add(new Screen(handle, (char)('A' + result.Count), new string(info.Device), info.Bounds, (info.Flags & 1) != 0, PhysicalId(info.Device)));
        }
        return result;
    }

    /// <summary>The monitor's own device path, which survives unplugging and reordering.</summary>
    static string PhysicalId(char* adapter)
    {
        var device = new DisplayDevice { Size = sizeof(DisplayDevice) };
        return Native.EnumDisplayDevices(adapter, 0, ref device, 1) != 0 ? new string(device.Id) : new string(adapter);
    }

    public static nint UnderCursor()
    {
        Native.GetCursorPos(out Point p);
        return Native.MonitorFromPoint(p, 2 /* nearest */);
    }

    /// <summary>One line per monitor: true size, scaling, refresh rate and HDR state.</summary>
    public static IEnumerable<string> Describe()
    {
        var details = DisplayDetails();
        foreach (Screen s in All())
        {
            Native.GetDpiForMonitor(s.Handle, 0, out uint dpi, out _);
            var (hdr, hz) = details.GetValueOrDefault(s.Device, ("unknown", 0));
            yield return $"Monitor {s.Letter}: {s.Width}x{s.Height}, {dpi * 100 / 96}% scaling, {hz:0} Hz, HDR {hdr}{(s.Primary ? ", main" : "")}";
        }
    }

    static Dictionary<string, (string Hdr, double Hz)> DisplayDetails()
    {
        const int PathSize = 72, ModeSize = 64;
        var result = new Dictionary<string, (string, double)>();
        if (Native.GetDisplayConfigBufferSizes(2, out int paths, out int modes) != 0) return result;
        byte[] pathData = new byte[paths * PathSize], modeData = new byte[modes * ModeSize];
        fixed (byte* p = pathData, m = modeData)
        {
            if (Native.QueryDisplayConfig(2, ref paths, p, ref modes, m, 0) != 0) return result;
            byte* packet = stackalloc byte[84];
            for (int i = 0; i < paths; i++)
            {
                byte* path = p + i * PathSize;
                // Source name: header (type, size, adapter, id) then char[32].
                Header(packet, 1, 84, *(long*)path, *(int*)(path + 8));
                if (Native.DisplayConfigGetDeviceInfo(packet) != 0) continue;
                string device = new((char*)(packet + 20));
                uint num = *(uint*)(path + 48), den = *(uint*)(path + 52);
                // Advanced colour: bit 0 supported, bit 1 enabled.
                Header(packet, 9, 32, *(long*)(path + 20), *(int*)(path + 28));
                string hdr = "unknown";
                if (Native.DisplayConfigGetDeviceInfo(packet) == 0)
                {
                    uint flags = *(uint*)(packet + 20);
                    hdr = (flags & 2) != 0 ? "on" : (flags & 1) != 0 ? "off" : "not supported";
                }
                result[device] = (hdr, den == 0 ? 0 : (double)num / den);
            }
        }
        return result;
    }

    static void Header(byte* packet, int type, int size, long adapter, int id)
    {
        new Span<byte>(packet, 84).Clear();
        *(int*)packet = type;
        *(int*)(packet + 4) = size;
        *(long*)(packet + 8) = adapter;
        *(int*)(packet + 16) = id;
    }
}
