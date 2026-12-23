namespace WorkLapse.Core;

public enum RecorderState { Waiting, Recording, Idle, Asleep, Paused, Error }

public readonly record struct Situation(
    bool Paused, bool LockedOrSuspended, bool HasError,
    bool FollowedAppInFront, bool RecordWhileIdle, TimeSpan IdleFor, TimeSpan IdleLimit,
    bool FrontIsFullScreen);

public static class RecorderLogic
{
    public static RecorderState Decide(in Situation s)
    {
        if (s.Paused) return RecorderState.Paused;
        if (s.LockedOrSuspended) return RecorderState.Asleep;
        if (s.HasError) return RecorderState.Error;
        // A followed app in full screen is work, not a game, so this comes before the full-screen check.
        if (s.FollowedAppInFront) return s.IdleFor >= s.IdleLimit && !s.RecordWhileIdle ? RecorderState.Idle : RecorderState.Recording;
        return s.FrontIsFullScreen ? RecorderState.Asleep : RecorderState.Waiting;
    }

    /// <summary>When the next snapshot is due: never sooner than the interval, nor within a second of switching to the app.</summary>
    public static long NextDue(long lastSnapshot, long appCameToFront, double intervalSeconds) =>
        Math.Max(lastSnapshot + (long)(intervalSeconds * 1000), appCameToFront + 1000);
}

/// <summary>Decides when the start and end sounds play: once per timelapse, never for Alt+Tab or a short break.</summary>
public sealed class Timelapse
{
    DateTime? last;

    public bool IsRunning(DateTime now, TimeSpan longestBreak) => last is { } t && now - t <= longestBreak;

    /// <summary>Call for each saved snapshot. True means a timelapse just started.</summary>
    public bool Snapshot(DateTime now, TimeSpan longestBreak)
    {
        bool started = !IsRunning(now, longestBreak);
        last = now;
        return started;
    }

    /// <summary>Call on pause, quit, or when the app closes. True means a running timelapse just ended.</summary>
    public bool End(DateTime now, TimeSpan longestBreak)
    {
        bool ended = IsRunning(now, longestBreak);
        last = null;
        return ended;
    }
}

/// <summary>A window of the followed app. Coverage is its share of its monitor, from 0 to 1.</summary>
public readonly record struct AppWindow(nint Handle, nint Monitor, double Coverage, long Area, bool UnderCursor, bool Active);

/// <summary>Remembers, for one app, which screen was recorded last and which window is the main one.</summary>
public sealed class ScreenChoice
{
    const double SmallPopup = 0.25;
    nint lastMonitor, mainWindow;

    /// <summary>The monitors to record now, usually one. Windows must be listed front to back.</summary>
    public List<nint> Pick(ScreenMode mode, nint cursorMonitor, IReadOnlyList<AppWindow> windows)
    {
        if (windows.Count == 0) return [];
        switch (mode)
        {
            case ScreenMode.MainWindow:
                if (!windows.Any(w => w.Handle == mainWindow)) mainWindow = windows.MaxBy(w => w.Area).Handle;
                return [windows.First(w => w.Handle == mainWindow).Monitor];

            case ScreenMode.EveryWindow:
                var all = windows.Where(w => w.Coverage >= SmallPopup).Select(w => w.Monitor).Distinct().ToList();
                return all.Count > 0 ? all : [Active()];

            default:
                bool working = windows.Any(w => w.UnderCursor && w.Coverage >= SmallPopup);
                if (working) lastMonitor = cursorMonitor;
                // Unsure: stay, unless the app has left that monitor.
                else if (!windows.Any(w => w.Monitor == lastMonitor && w.Coverage >= SmallPopup)) lastMonitor = Active();
                return [lastMonitor];
        }

        nint Active()
        {
            foreach (AppWindow w in windows)
                if (w.Active && w.Coverage >= SmallPopup) return w.Monitor;
            return windows.MaxBy(w => w.Area).Monitor;
        }
    }
}

/// <summary>Finds out whether anything visible changed, using a small greyscale copy.</summary>
public static unsafe class FrameCompare
{
    public const int Columns = 160, Rows = 90;
    const int ChangeThreshold = 3;

    public static byte[] Shrink(byte* bgrx, int width, int height, int stride)
    {
        var small = new byte[Columns * Rows];
        for (int r = 0; r < Rows; r++)
        {
            int y0 = r * height / Rows, y1 = Math.Max(y0 + 1, (r + 1) * height / Rows);
            for (int c = 0; c < Columns; c++)
            {
                int x0 = c * width / Columns, x1 = Math.Max(x0 + 1, (c + 1) * width / Columns);
                int sum = 0, n = 0;
                for (int y = y0; y < y1; y += 2)
                {
                    byte* p = bgrx + (long)y * stride + x0 * 4;
                    for (int x = x0; x < x1; x += 2, p += 8, n++) sum += p[0] + p[1] * 2 + p[2];
                }
                small[r * Columns + c] = (byte)(sum / (4 * n));
            }
        }
        return small;
    }

    /// <summary>Looks at the most-changed block, not the average, so small brush strokes still count.</summary>
    public static bool Changed(byte[]? before, byte[] now)
    {
        if (before is null) return true;
        for (int i = 0; i < now.Length; i++)
            if (Math.Abs(before[i] - now[i]) >= ChangeThreshold) return true;
        return false;
    }
}

public readonly record struct Hotkey(uint Modifiers, uint Key)
{
    public static Hotkey? Parse(string? text)
    {
        uint mods = 0, key = 0;
        foreach (string part in (text ?? "").Split('+', StringSplitOptions.TrimEntries))
        {
            string p = part.ToUpperInvariant();
            if (p == "ALT") mods |= 1;
            else if (p is "CTRL" or "CONTROL") mods |= 2;
            else if (p == "SHIFT") mods |= 4;
            else if (p == "WIN") mods |= 8;
            else if (key != 0) return null;
            else if (p.Length == 1 && char.IsAsciiLetterOrDigit(p[0])) key = p[0];
            else if (p.Length is 2 or 3 && p[0] == 'F' && int.TryParse(p[1..], out int f) && f is >= 1 and <= 24) key = 0x70 + (uint)f - 1;
            else return null;
        }
        // Needs Ctrl, Alt or Win, or it would swallow normal typing.
        return key != 0 && (mods & 0b1011) != 0 ? new Hotkey(mods, key) : null;
    }
}
