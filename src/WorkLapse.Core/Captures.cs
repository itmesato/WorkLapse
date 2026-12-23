using System.Globalization;

namespace WorkLapse.Core;

/// <summary>One saved image. App and Day are shared strings, so 50,000 of these stay small.</summary>
public readonly record struct Capture(DateTime Time, string App, string Day, char Monitor)
{
    public string PathIn(string root) => Path.Combine(root, Day, App, Naming.FileName(Time, Monitor));
}

public static class Naming
{
    public static string FileName(DateTime time, char monitor) =>
        string.Create(CultureInfo.InvariantCulture, $"{time:yyyyMMdd_HHmmss_fff}_{monitor}.jpg");

    public static bool TryParse(ReadOnlySpan<char> file, out DateTime time, out char monitor)
    {
        time = default;
        monitor = 'A';
        if (file.Length != 25 || !file[21..].Equals(".jpg", StringComparison.OrdinalIgnoreCase) || file[19] != '_' || !char.IsAsciiLetterUpper(file[20])) return false;
        monitor = file[20];
        return DateTime.TryParseExact(file[..19], "yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    /// <summary>A late night belongs to the day it started in.</summary>
    public static DateTime WorkDay(DateTime time, int dayEndHour) => time.AddHours(-dayEndHour).Date;

    public static string DayFolder(DateTime time, int dayEndHour) => WorkDay(time, dayEndHour).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

public static class Library
{
    /// <summary>Reads every capture from file names alone, oldest first. No image is opened.</summary>
    public static List<Capture> Scan(string root)
    {
        var all = new List<Capture>();
        var names = new Dictionary<string, string>();
        if (!Directory.Exists(root)) return all;
        foreach (string dayPath in Directory.EnumerateDirectories(root))
        {
            string day = Path.GetFileName(dayPath);
            if (!DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) continue;
            foreach (string appPath in Directory.EnumerateDirectories(dayPath))
            {
                string app = Path.GetFileName(appPath);
                app = names.TryGetValue(app, out string? shared) ? shared : names[app] = app;
                foreach (string file in Directory.EnumerateFiles(appPath, "*.jpg"))
                    if (Naming.TryParse(Path.GetFileName(file.AsSpan()), out DateTime time, out char monitor))
                        all.Add(new Capture(time, app, day, monitor));
            }
        }
        all.Sort(ByTime);
        return all;
    }

    /// <summary>Understands root\day\app\file.jpg, for captures that appear while the Viewer is open.</summary>
    public static bool TryParsePath(string root, string path, out Capture capture)
    {
        capture = default;
        string[] parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
        if (parts.Length != 3 || !Naming.TryParse(parts[2], out DateTime time, out char monitor)) return false;
        capture = new Capture(time, parts[1], parts[0], monitor);
        return true;
    }

    public static int ByTime(Capture a, Capture b)
    {
        int c = a.Time.CompareTo(b.Time);
        return c != 0 ? c : a.Monitor.CompareTo(b.Monitor);
    }

    /// <summary>Index of the first capture at or after a time. The list must be in time order.</summary>
    public static int LowerBound(IReadOnlyList<Capture> list, DateTime time)
    {
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (list[mid].Time < time) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    public static int Nearest(IReadOnlyList<Capture> list, DateTime time)
    {
        if (list.Count == 0) return -1;
        int i = LowerBound(list, time);
        if (i == list.Count) return i - 1;
        return i > 0 && time - list[i - 1].Time < list[i].Time - time ? i - 1 : i;
    }
}

public sealed class Session
{
    public required string App { get; init; }
    public required DateTime Start { get; init; }
    public DateTime End { get; set; }
    public int Count { get; set; }
    /// <summary>1, 2, 3... for each app within its work day.</summary>
    public int Number { get; set; }
    /// <summary>Monitors recorded side by side ("Every window separately"). Empty when it is one track.</summary>
    public SortedSet<char> Tracks { get; } = [];
}

public static class Sessions
{
    /// <summary>One app's work without a break longer than the limit. Other apps in between don't split it.</summary>
    public static List<Session> Group(IReadOnlyList<Capture> captures, TimeSpan longestBreak, int dayEndHour)
    {
        var result = new List<Session>();
        var open = new Dictionary<string, (Session Session, Capture Last)>();
        var numbers = new Dictionary<(string, DateTime), int>();
        foreach (Capture c in captures)
        {
            if (open.TryGetValue(c.App, out var o) && c.Time - o.Session.End <= longestBreak)
            {
                // Two monitors within a second of each other can only come from separate tracks.
                if (c.Monitor != o.Last.Monitor && c.Time - o.Last.Time < TimeSpan.FromSeconds(0.9))
                {
                    o.Session.Tracks.Add(c.Monitor);
                    o.Session.Tracks.Add(o.Last.Monitor);
                }
                o.Session.End = c.Time;
                o.Session.Count++;
                open[c.App] = (o.Session, c);
                continue;
            }
            var key = (c.App, Naming.WorkDay(c.Time, dayEndHour));
            int number = numbers[key] = numbers.GetValueOrDefault(key) + 1;
            var s = new Session { App = c.App, Start = c.Time, End = c.Time, Count = 1, Number = number };
            result.Add(s);
            open[c.App] = (s, c);
        }
        return result;
    }

    /// <summary>Estimated hours: gaps between frames count only when shorter than the idle limit.</summary>
    public static Dictionary<string, TimeSpan> Hours(IEnumerable<Capture> captures, TimeSpan idleLimit)
    {
        var total = new Dictionary<string, TimeSpan>();
        var last = new Dictionary<string, DateTime>();
        foreach (Capture c in captures)
        {
            TimeSpan gap = last.TryGetValue(c.App, out DateTime before) ? c.Time - before : TimeSpan.Zero;
            total[c.App] = total.GetValueOrDefault(c.App) + (gap <= idleLimit ? gap : TimeSpan.Zero);
            last[c.App] = c.Time;
        }
        return total;
    }
}
