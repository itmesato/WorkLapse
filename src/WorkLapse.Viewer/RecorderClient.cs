using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

/// <summary>Talks to the Recorder's hidden window. Works, and says so, when the Recorder isn't running.</summary>
static class RecorderClient
{
    public static string Exe => Path.Combine(AppContext.BaseDirectory, "WorkLapse.exe");

    /// <summary>State and the index of the app in front (-1 for none), or null when not running.</summary>
    public static (RecorderState State, int App)? Status()
    {
        nint window = FindWindowW(RecorderMessages.WindowClass, null);
        if (window == 0 || SendMessageTimeoutW(window, RecorderMessages.Status, 0, 0, 2 /* give up if hung */, 200, out nint r) == 0 || r == 0) return null;
        return ((RecorderState)(((int)r & 255) - 1), ((int)r >> 8) - 1);
    }

    public static void Send(uint message)
    {
        nint window = FindWindowW(RecorderMessages.WindowClass, null);
        if (window != 0) PostMessageW(window, message, 0, 0);
    }

    public static bool Start(bool paused = false)
    {
        if (!File.Exists(Exe)) return false;
        Process.Start(new ProcessStartInfo(Exe, paused ? "--background --paused" : "--background") { UseShellExecute = false })?.Dispose();
        return true;
    }

    /// <summary>Asks the Recorder to quit. True when it has ended, or wasn't running.</summary>
    public static bool QuitAndWait(TimeSpan limit)
    {
        nint window = FindWindowW(RecorderMessages.WindowClass, null);
        if (window == 0) return true;
        GetWindowThreadProcessId(window, out int id);
        try
        {
            using Process p = Process.GetProcessById(id);
            PostMessageW(window, RecorderMessages.Quit, 0, 0);
            return p.WaitForExit(limit);
        }
        catch (ArgumentException) { return true; } // ended just now
    }

    public static void AllowOthersToFront() => AllowSetForegroundWindow(-1);

    public static void DarkTitleBar(nint window)
    {
        int on = 1, colour = 0x141211; // BGR of the background
        DwmSetWindowAttribute(window, 20, ref on, 4);
        DwmSetWindowAttribute(window, 35, ref colour, 4);
    }

    /// <summary>Moves files to the Recycle Bin. Returns false if Windows reported a problem or it was cancelled.</summary>
    public static bool Recycle(IEnumerable<string> files)
    {
        nint list = Marshal.StringToHGlobalUni(string.Join('\0', files) + "\0\0");
        try
        {
            // Delete, allow undo, no "are you sure", no progress window, but warn before deleting for good.
            var op = new FileOperation { Action = 3, From = list, Flags = 0x40 | 0x10 | 0x4 | 0x4000 };
            return SHFileOperationW(ref op) == 0 && op.Aborted == 0;
        }
        finally { Marshal.FreeHGlobal(list); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct FileOperation { public nint Window; public uint Action; public nint From, To; public ushort Flags; public int Aborted; public nint Names, Title; }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string cls, string? title);
    [DllImport("user32")] static extern nint SendMessageTimeoutW(nint window, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32")] static extern int PostMessageW(nint window, uint msg, nint w, nint l);
    [DllImport("user32")] static extern int AllowSetForegroundWindow(int pid);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint window, out int pid);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("shell32")] static extern int SHFileOperationW(ref FileOperation op);
}
