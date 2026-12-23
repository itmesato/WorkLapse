using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WorkLapse.Snapshots;

/// <summary>One full-resolution copy of a monitor. Exists only from the snapshot until the file is saved.</summary>
sealed unsafe class Frame(int width, int height, byte* pixels, int stride, Action free) : IDisposable
{
    public int Width => width;
    public int Height => height;
    public byte* Pixels => pixels; // BGRX, top row first
    public int Stride => stride;

    public void Dispose() => free();

    /// <summary>Method 1: a plain GDI copy from the desktop. Needs no graphics device.</summary>
    public static Frame FromDesktop(Rect r)
    {
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        nint screen = Native.GetDC(0), dc = 0, bitmap = 0, oldBitmap = 0;
        try
        {
            var info = new BitmapInfoHeader { Size = sizeof(BitmapInfoHeader), Width = width, Height = -height, Planes = 1, BitCount = 32 };
            dc = Native.CreateCompatibleDC(screen);
            bitmap = Native.CreateDIBSection(screen, info, 0, out byte* bits, 0, 0);
            if (dc == 0 || bitmap == 0) throw new InvalidOperationException("Could not allocate the frame buffer.");
            oldBitmap = Native.SelectObject(dc, bitmap);
            if (Native.BitBlt(dc, 0, 0, width, height, screen, r.Left, r.Top, 0x00CC0020 /* copy */) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            Native.GdiFlush();
            return new Frame(width, height, bits, width * 4, Free);
        }
        catch { Free(); throw; }
        finally { Native.ReleaseDC(0, screen); }

        void Free()
        {
            if (oldBitmap != 0) Native.SelectObject(dc, oldBitmap);
            if (bitmap != 0) Native.DeleteObject(bitmap);
            if (dc != 0) Native.DeleteDC(dc);
        }
    }

    /// <summary>Share of sampled pixels that are pure black. A viewport that failed to capture pushes this up.</summary>
    public double BlackPercent()
    {
        int black = 0, total = 0;
        for (int y = 4; y < height; y += 8)
        {
            uint* row = (uint*)(pixels + (long)y * stride);
            for (int x = 4; x < width; x += 8, total++)
                if ((row[x] & 0xFFFFFF) == 0) black++;
        }
        return 100.0 * black / total;
    }
}
