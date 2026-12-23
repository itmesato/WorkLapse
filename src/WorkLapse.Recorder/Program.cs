using System.Diagnostics;
using WorkLapse.Core;

namespace WorkLapse.Recorder;

static class Program
{
    public static int Main(string[] args)
    {
        if (args is ["--capture-helper"]) return CaptureHelper.Run();
        if (args is ["--chime", var which]) { Chime.Play(which == "start"); return 0; }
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
