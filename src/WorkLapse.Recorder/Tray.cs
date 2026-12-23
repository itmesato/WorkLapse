using WorkLapse.Core;

namespace WorkLapse.Recorder;

/// <summary>The tray icon. All looks are drawn once at start, then only swapped.</summary>
sealed unsafe class Tray(nint window, uint callback)
{
    readonly nint[] icons = [.. Enum.GetValues<IconLook>().Select(CreateIcon)];
    IconLook look;
    string tip = "WorkLapse";

    public void Add() => Send(0, 1 | 2 | 4); // message, icon, tip
    public void Remove() => Send(2, 0);

    public void Show(IconLook newLook, string newTip)
    {
        if (newLook == look && newTip == tip) return;
        (look, tip) = (newLook, newTip);
        Send(1, 2 | 4);
    }

    public void Notify(string title, string text) => Send(1, 2 | 4 | 0x10, title, text);

    void Send(uint action, uint flags, string title = "", string info = "")
    {
        var d = new TrayData { Size = sizeof(TrayData), Window = window, Id = 1, Flags = flags, Callback = callback, Icon = icons[(int)look], InfoFlags = 2 | 0x10 /* warning, silent */ };
        Copy(tip, d.Tip, 128);
        Copy(info, d.Info, 256);
        Copy(title, d.Title, 64);
        Win32.NotifyIcon(action, ref d);

        static void Copy(string text, char* to, int size) => text.AsSpan(0, Math.Min(text.Length, size - 1)).CopyTo(new Span<char>(to, size));
    }

    static nint CreateIcon(IconLook look)
    {
        int size = Math.Max(16, Win32.GetSystemMetrics(49 /* small icon width */));
        uint[] pixels = IconArt.Draw(size, look);
        byte[] mask = new byte[(size + 15) / 16 * 2 * size];
        fixed (uint* p = pixels)
        fixed (byte* m = mask)
        {
            var info = new IconInfo { IsIcon = 1, Color = Win32.CreateBitmap(size, size, 1, 32, p), Mask = Win32.CreateBitmap(size, size, 1, 1, m) };
            nint icon = Win32.CreateIconIndirect(info);
            Snapshots.Native.DeleteObject(info.Color);
            Snapshots.Native.DeleteObject(info.Mask);
            return icon;
        }
    }
}
