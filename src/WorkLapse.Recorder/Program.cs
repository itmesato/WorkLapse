using System.Diagnostics;
using WorkLapse.Core;

namespace WorkLapse.Recorder;

static class Program
{
    public static int Main(string[] args)
    {
        if (args is ["--capture-helper"]) return CaptureHelper.Run();
        if (args is ["--chime", var which]) { Chime.Play(which == "start"); return 0; }
        if (args is ["--quit", var folder]) return Quit(folder) ? 0 : 1;
        bool background = args.Contains("--background");

        using var only = new Mutex(true, AppPaths.InstanceName("WorkLapse.Recorder"), out bool first);
        if (!first)
        {
            nint running = Win32.FindWindow(RecorderMessages.WindowClass, null);
            Win32.AllowSetForegroundWindow(uint.MaxValue);
            if (running != 0 && !background) Win32.PostMessage(running, RecorderMessages.OpenViewer, 0, 0);
            return 0;
        }
        // Nothing is recorded until Start is pressed on the first-run screen, which creates the settings file.
        if (!Settings.Exists) { OpenViewer(); return 0; }
        new Recorder().Run(openViewer: !background, startPaused: args.Contains("--paused"));
        return 0;
    }

    /// <summary>For the installer: closes the WorkLapse in this folder, and no other copy. True when nothing is left running.</summary>
    static bool Quit(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        List<Process> mine = [.. Process.GetProcessesByName("WorkLapse").Concat(Process.GetProcessesByName("WorkLapse.Viewer")).Where(p => p.Id != Environment.ProcessId && IsIn(p))];
        nint window = Win32.FindWindow(RecorderMessages.WindowClass, null);
        uint recorder = window == 0 ? 0 : Desktop.ProcessOf(window);
        foreach (Process p in mine)
            if (p.Id == recorder) Win32.PostMessage(window, RecorderMessages.Quit, 0, 0);
            else if (p.ProcessName == "WorkLapse.Viewer") p.CloseMainWindow();
        long end = Environment.TickCount64 + 10000;
        return mine.All(p => p.WaitForExit((int)Math.Max(1, end - Environment.TickCount64)));

        bool IsIn(Process p)
        {
            try { return string.Equals(Path.GetDirectoryName(p.MainModule?.FileName), folder, StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
        }
    }

    public static void OpenViewer()
    {
        string viewer = Path.Combine(AppContext.BaseDirectory, "WorkLapse.Viewer.exe");
        if (File.Exists(viewer)) Process.Start(new ProcessStartInfo(viewer) { UseShellExecute = false })?.Dispose();
    }

    public static void StartSelf(params string[] args)
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { } // a missing sound must not stop recording
    }
}
