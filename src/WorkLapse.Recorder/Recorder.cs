using System.Runtime.InteropServices;
using WorkLapse.Core;
using WorkLapse.Snapshots;

namespace WorkLapse.Recorder;

/// <summary>The tray program: a hidden window that reacts to Windows' events. It has no timers while Waiting or Asleep.</summary>
sealed unsafe class Recorder
{
    const uint TrayMessage = 0x8000 + 1, ResultMessage = 0x8000 + 2;
    const nuint TickTimer = 1, FlashTimer = 2, HelperTimer = 3, SettleTimer = 4;
    const uint CmdPause = 1, CmdPauseHour = 2, CmdOpen = 3, CmdQuit = 4;
    static Recorder me = null!;

    Settings settings = Settings.Load();
    readonly MonitorLetters letters = new();
    readonly Timelapse timelapse = new();
    readonly Dictionary<string, ScreenChoice> choices = [];
    readonly List<nint> recordedProcesses = [];
    readonly HashSet<uint> recordedIds = [];
    readonly uint taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");
    nint window;
    Tray tray = null!;
    HelperLink helper = null!;

    RecorderState state = RecorderState.Waiting;
    AppEntry? frontApp;
    uint frontProcess;
    string? lastApp, error;
    long cameToFront, lastSnapshot = long.MinValue / 2, lastSaved = long.MinValue / 2, pausedUntil, errorSince;
    bool paused, locked, suspended, flashing, warned, quit;
    int failures, framesToday;
    string countedDay = "";

    /// <summary>Windows 10 flashes a yellow border around the screen for the graphics-card method, so copy the desktop there.</summary>
    static readonly bool PlainCopy = Environment.OSVersion.Version.Build < 22000;

    long Now => Environment.TickCount64;

    /// <summary>An update restarts this program. If it was paused, it must stay paused.</summary>
    public void Run(bool openViewer, bool startPaused)
    {
        me = this;
        paused = startPaused;
        Win32.PreferEfficiency();
        nint instance = Win32.GetModuleHandle(null);
        fixed (char* name = RecorderMessages.WindowClass)
        {
            var c = new WindowClass { Size = sizeof(WindowClass), Proc = &WindowProc, Instance = instance, Name = name };
            Win32.RegisterClass(ref c);
        }
        window = Win32.CreateWindow(0, RecorderMessages.WindowClass, "WorkLapse", 0, 0, 0, 0, 0, 0, 0, instance, 0);
        tray = new Tray(window, TrayMessage);
        helper = new HelperLink(window, ResultMessage);
        tray.Add();
        SetHotkey();
        foreach (Screen s in Screens.All().OrderByDescending(s => s.Primary)) letters.For(s); // the main monitor becomes A
        Win32.WTSRegisterSessionNotification(window, 0);
        Win32.SetWinEventHook(3, 3, 0, &OnForeground, 0, 0, 0 /* out of context */);
        CountToday();
        Evaluate();
        if (openViewer) Program.OpenViewer();

        while (!quit)
        {
            // Also wakes when a recorded app closes, for the end sound.
            uint count = (uint)recordedProcesses.Count, woke;
            fixed (nint* handles = CollectionsMarshal.AsSpan(recordedProcesses))
                woke = Win32.MsgWaitForMultipleObjectsEx(count, handles, uint.MaxValue, 0x04FF /* all input */, 4 /* also already queued */);
            if (woke < count) AppClosed((int)woke);
            while (!quit && Win32.PeekMessage(out Message m, 0, 0, 0, 1) != 0) Win32.DispatchMessage(m);
        }
        helper.Stop();
        tray.Remove();
    }

    [UnmanagedCallersOnly]
    static void OnForeground(nint hook, uint e, nint w, int obj, int child, uint thread, uint time) => me.Evaluate();

    [UnmanagedCallersOnly]
    static nint WindowProc(nint w, uint msg, nuint wp, nint lp) =>
        me.Handle(msg, wp, lp) is { } answer ? answer : Win32.DefWindowProc(w, msg, wp, lp);

    nint? Handle(uint msg, nuint w, nint l)
    {
        if (msg == taskbarCreated && taskbarCreated != 0) { tray.Add(); return 0; } // Explorer restarted
        switch (msg)
        {
            case 0x0113: // timer
                Win32.KillTimer(window, w);
                if (w == TickTimer) Tick();
                else if (w == FlashTimer) { flashing = false; ShowState(); }
                else if (w == HelperTimer) { if (state != RecorderState.Recording) helper.Stop(); }
                else if (w == SettleTimer) Evaluate(); // a game may have gone full screen since
                return 0;
            case ResultMessage: Result((SnapResult)w, (int)l); return 0;
            case TrayMessage:
                if ((l & 0xFFFF) == 0x0202) Program.OpenViewer(); // left button up
                else if ((l & 0xFFFF) == 0x0205) ShowMenu(); // right button up
                return 0;
            case 0x0312: TogglePause(); return 0; // hotkey
            case 0x02B1: // session change
                if (w == 7) locked = true; else if (w == 8) { locked = false; cameToFront = Now; }
                Evaluate();
                return 0;
            case 0x0218: // power
                if (w == 4) suspended = true; else if (w is 7 or 18) { suspended = false; cameToFront = Now; }
                Evaluate();
                return 1;
            case 0x007E: Evaluate(); return 0; // monitors changed
            case 0x0016: if (w != 0) quit = true; return 0; // Windows is shutting down
            case RecorderMessages.SettingsChanged:
                settings = Settings.Load();
                choices.Clear();
                error = null;
                CountToday();
                SetHotkey();
                frontProcess = 0; // match again
                Evaluate();
                return 0;
            case RecorderMessages.OpenViewer: Program.OpenViewer(); return 0;
            case RecorderMessages.TogglePause: TogglePause(); return 0;
            case RecorderMessages.Quit: Quit(); return 0;
            case RecorderMessages.Status:
                int app = frontApp is null ? -1 : settings.Apps.IndexOf(frontApp);
                return 1 + (int)state + (app + 1) * 256;
        }
        return null;
    }

    /// <summary>Works out the state from scratch. Safe to call at any time.</summary>
    void Evaluate()
    {
        nint front = Native.GetForegroundWindow();
        uint pid = Desktop.ProcessOf(front);
        if (pid != frontProcess || pid == 0)
        {
            AppEntry? app = Desktop.ExeName(pid) is { } exe ? settings.Match(exe) : null;
            if (app is not null && app != frontApp) cameToFront = Now;
            (frontApp, frontProcess) = (app, pid);
            if (app is null) SetTimer(SettleTimer, 3000);
        }
        if (paused && pausedUntil != 0 && Now >= pausedUntil) paused = false;

        var before = state;
        state = RecorderLogic.Decide(new Situation(paused, locked || suspended, error is not null,
            frontApp is not null, frontApp?.RecordWhileIdle ?? false, Desktop.IdleFor(), settings.IdleLimit,
            frontApp is null && Desktop.IsFullScreen(front)));

        Win32.KillTimer(window, TickTimer);
        switch (state)
        {
            case RecorderState.Recording:
                SetTimer(TickTimer, RecorderLogic.NextDue(lastSnapshot, cameToFront, settings.IntervalSeconds) - Now);
                break;
            case RecorderState.Idle: SetTimer(TickTimer, 2000); break; // only to notice that I'm back
            case RecorderState.Error: SetTimer(TickTimer, 30000); break;
            case RecorderState.Paused when pausedUntil != 0: SetTimer(TickTimer, pausedUntil - Now); break;
        }
        if (state == before) { ShowState(); return; }

        if (state is RecorderState.Asleep or RecorderState.Paused)
        {
            helper.Stop();
            Win32.SetProcessWorkingSetSize(Native.GetCurrentProcess(), -1, -1);
        }
        else if (state != RecorderState.Recording && helper.IsRunning) SetTimer(HelperTimer, 30000); // survives quick Alt+Tabs
        ShowState();
    }

    void Tick()
    {
        if (error is not null && Now - errorSince >= 30000) { error = null; failures = Math.Max(0, failures - 1); }
        if (helper.IsStuck) { helper.Stop(kill: true); Failed(); }
        Evaluate();
        if (state != RecorderState.Recording || Now < RecorderLogic.NextDue(lastSnapshot, cameToFront, settings.IntervalSeconds) - 15) return;
        lastSnapshot = Now;
        if (helper.Pending == 0) Snap(); // never build a backlog
        Evaluate(); // sets the next timer
    }

    void Snap()
    {
        AppEntry app = frontApp!;
        if (Problem() is { } problem) { Stop(problem); return; }
        if (!choices.TryGetValue(app.Name, out ScreenChoice? choice)) choices[app.Name] = choice = new ScreenChoice();
        List<nint> monitors = choice.Pick(settings.Screen, Screens.UnderCursor(), Desktop.WindowsOf(app, Native.GetForegroundWindow()));
        if (monitors.Count == 0) return;
        DateTime time = DateTime.Now;
        string folder = Path.Combine(settings.CapturesFolder, Naming.DayFolder(time, settings.DayEndHour), AppPresets.FolderName(app.Name));
        foreach (Screen s in Screens.All())
        {
            if (!monitors.Contains(s.Handle)) continue;
            char letter = letters.For(s);
            try
            {
                helper.Send(new SnapOrder(s.Handle, letter, s.Width, s.Height, s.Bounds.Left, s.Bounds.Top, frontProcess, settings.JpegQuality,
                    settings.SkipUnchanged, PlainCopy || settings.CaptureMethod == "gdi", settings.MaxHeight, Path.Combine(folder, Naming.FileName(time, letter))));
            }
            catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception) { Failed(); return; }
            time = time.AddMilliseconds(1);
        }
        lastApp = app.Name;
    }

    void Result(SnapResult result, int generation)
    {
        if (!helper.Accept(generation, result)) return;
        switch (result)
        {
            case SnapResult.Failed or SnapResult.HelperGone: Failed(); return;
            case SnapResult.CantSave:
                if (++failures >= 2) Stop("Windows won't let WorkLapse save in the captures folder. If Controlled Folder Access is on, allow WorkLapse in Windows Security.");
                return;
            case SnapResult.LeftApp: return;
        }
        failures = 0;
        warned = false;
        lastSaved = Now;
        // An unchanged screen still means the timelapse is running.
        bool started = timelapse.Snapshot(DateTime.Now, settings.SessionBreak);
        if (started) ForgetProcesses();
        Remember(frontProcess);
        if (started && settings.Sounds) Chime.PlayInBackground(start: true);
        if (result != SnapResult.Saved) return;
        string day = Naming.DayFolder(DateTime.Now, settings.DayEndHour);
        if (day != countedDay) CountToday(); else framesToday++;
        flashing = true;
        SetTimer(FlashTimer, 250);
        ShowState();
    }

    void Failed()
    {
        // Single failures are normal while Windows shows an admin prompt.
        if (++failures >= 5) Stop("Snapshots keep failing. Trying again every 30 seconds.");
    }

    void Stop(string problem)
    {
        error = problem;
        errorSince = Now;
        if (!warned) tray.Notify("WorkLapse isn't recording", problem);
        warned = true;
        Evaluate();
    }

    string? Problem()
    {
        try
        {
            if (!Directory.Exists(settings.CapturesFolder))
            {
                if (settings.CapturesFolder != AppPaths.DefaultCaptures) return "The captures folder is missing: " + settings.CapturesFolder;
                Directory.CreateDirectory(settings.CapturesFolder);
            }
            long free = new DriveInfo(Path.GetPathRoot(settings.CapturesFolder)!).AvailableFreeSpace;
            return free < 10L << 30 ? "Less than 10 GB free on the captures drive." : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return "Can't use the captures folder: " + settings.CapturesFolder; }
    }

    // --- Timelapse end ---

    void Remember(uint pid)
    {
        if (pid == 0 || recordedProcesses.Count >= 60 || !recordedIds.Add(pid)) return;
        nint handle = Native.OpenProcess(0x100000 /* wait only */, 0, pid);
        if (handle != 0) recordedProcesses.Add(handle);
    }

    void AppClosed(int index)
    {
        Native.CloseHandle(recordedProcesses[index]);
        recordedProcesses.RemoveAt(index);
        if (recordedProcesses.Count == 0) EndTimelapse(); // other apps from this timelapse may still be open
    }

    void EndTimelapse()
    {
        ForgetProcesses();
        if (timelapse.End(DateTime.Now, settings.SessionBreak) && settings.Sounds) Chime.PlayInBackground(start: false);
    }

    void ForgetProcesses()
    {
        foreach (nint h in recordedProcesses) Native.CloseHandle(h);
        recordedProcesses.Clear();
        recordedIds.Clear();
    }

    // --- Tray ---

    void TogglePause() => Pause(!paused, 0);

    void Pause(bool on, long until)
    {
        paused = on;
        pausedUntil = until;
        if (on) EndTimelapse();
        Evaluate();
    }

    void Quit()
    {
        EndTimelapse();
        quit = true;
    }

    void ShowState()
    {
        if (state != RecorderState.Recording) flashing = false;
        IconLook look = state switch
        {
            RecorderState.Error => IconLook.Error,
            RecorderState.Recording => flashing ? IconLook.Snapshot : IconLook.Recording,
            _ => IconLook.Idle,
        };
        tray.Show(look, "WorkLapse: " + Status());
    }

    string Status()
    {
        string frames = framesToday == 1 ? "1 frame today" : $"{framesToday} frames today";
        return state switch
        {
            RecorderState.Paused => pausedUntil == 0 ? "paused, " + frames : $"paused until {Words.Time(DateTime.Now.AddMilliseconds(pausedUntil - Now))}",
            RecorderState.Error => error ?? "problem",
            RecorderState.Recording => $"recording {frontApp?.Name}, {frames}",
            RecorderState.Idle => $"idle in {frontApp?.Name}, {frames}",
            // Opening this menu puts the taskbar in front, so say what was happening just before.
            _ when Now - lastSaved < 60000 => $"recording {lastApp}, {frames}",
            _ => "waiting for a creative app, " + frames,
        };
    }

    void ShowMenu()
    {
        string status = Status();
        nint menu = Win32.CreatePopupMenu();
        Win32.AppendMenu(menu, 1 /* greyed */, 0, char.ToUpperInvariant(status[0]) + status[1..]);
        Win32.AppendMenu(menu, 0x800, 0, null);
        Win32.AppendMenu(menu, 0, CmdPause, (paused ? "Resume" : "Pause") + "\t" + settings.Hotkey);
        if (!paused) Win32.AppendMenu(menu, 0, CmdPauseHour, "Pause for 1 hour");
        Win32.AppendMenu(menu, 0, CmdOpen, "Open WorkLapse");
        Win32.AppendMenu(menu, 0x800, 0, null);
        Win32.AppendMenu(menu, 0, CmdQuit, "Quit");
        Native.GetCursorPos(out Point p);
        Win32.SetForegroundWindow(window); // so the menu closes when I click elsewhere
        int chosen = Win32.TrackPopupMenu(menu, 0x0100 | 0x0080 /* return the choice, no notifications */, p.X, p.Y, 0, window, 0);
        Win32.DestroyMenu(menu);
        switch ((uint)chosen)
        {
            case CmdPause: TogglePause(); break;
            case CmdPauseHour: Pause(true, Now + 3600_000); break;
            case CmdOpen: Program.OpenViewer(); break;
            case CmdQuit: Quit(); break;
        }
    }

    void SetHotkey()
    {
        Win32.UnregisterHotKey(window, 1);
        if (Hotkey.Parse(settings.Hotkey) is { } h) Win32.RegisterHotKey(window, 1, h.Modifiers | 0x4000 /* no repeat */, h.Key);
    }

    void CountToday()
    {
        countedDay = Naming.DayFolder(DateTime.Now, settings.DayEndHour);
        string folder = Path.Combine(settings.CapturesFolder, countedDay);
        try { framesToday = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.jpg", SearchOption.AllDirectories).Count() : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { framesToday = 0; }
    }

    void SetTimer(nuint id, long ms) => Win32.SetCoalescableTimer(window, id, (uint)Math.Clamp(ms, 10, int.MaxValue), 0, id == FlashTimer ? 0u : 50u);
}
