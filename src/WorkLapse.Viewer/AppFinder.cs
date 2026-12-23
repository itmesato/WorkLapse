using System.Diagnostics;
using System.IO;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

/// <summary>Finds installed apps from Start menu and desktop shortcuts, plus whatever is running.</summary>
static class AppFinder
{
    public static HashSet<string> FindInstalled(IEnumerable<AppEntry> apps)
    {
        var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Process p in Process.GetProcesses()) using (p) exes.Add(p.ProcessName + ".exe");

        // Shortcut targets, through the Windows Script shell. Needs a single-threaded apartment.
        var thread = new Thread(() =>
        {
            if (Type.GetTypeFromProgID("WScript.Shell") is not { } type || Activator.CreateInstance(type) is not { } shell) return;
            Environment.SpecialFolder[] places = [Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.DesktopDirectory];
            var everything = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
            foreach (string folder in places.Select(Environment.GetFolderPath).Where(Directory.Exists))
                foreach (string link in Directory.EnumerateFiles(folder, "*.lnk", everything))
                    try
                    {
                        string target = ((dynamic)shell).CreateShortcut(link).TargetPath;
                        if (File.Exists(target)) exes.Add(Path.GetFileName(target));
                    }
                    catch (Exception) { } // a broken shortcut
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return [.. apps.Where(a => exes.Any(e => AppPresets.IsMatch(a, e))).Select(a => a.Name)];
    }

    /// <summary>The .exe a file is or points to, or null. Call from the window's thread.</summary>
    public static string? TargetOf(string path)
    {
        string? target = path;
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            try { target = Type.GetTypeFromProgID("WScript.Shell") is { } type ? ((dynamic)Activator.CreateInstance(type)!).CreateShortcut(path).TargetPath : null; }
            catch (Exception) { return null; } // a broken shortcut
        return target is not null && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target) ? target : null;
    }

    /// <summary>Running programs with a window, for "Add an open app".</summary>
    public static List<(string Name, string Exe)> Running(Settings settings)
    {
        var result = new List<(string, string)>();
        foreach (Process p in Process.GetProcesses())
            using (p)
            {
                if (p.MainWindowHandle == 0) continue;
                string exe = p.ProcessName + ".exe";
                if (exe.StartsWith("WorkLapse", StringComparison.OrdinalIgnoreCase) || exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (settings.Apps.Any(a => AppPresets.IsMatch(a, exe)) || result.Any(r => r.Item2 == exe)) continue;
                result.Add((NameOf(p), exe));
            }
        return [.. result.OrderBy(r => r.Item1)];

        static string NameOf(Process p)
        {
            try { return p.MainModule?.FileVersionInfo.FileDescription is { Length: > 1 and < 40 } d ? d.Trim() : p.ProcessName; }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return p.ProcessName; }
        }
    }
}
