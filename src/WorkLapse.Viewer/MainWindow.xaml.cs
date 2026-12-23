using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

public partial class MainWindow : Window
{
    static readonly double[] Speeds = [0.25, 0.5, 1, 2, 4];

    internal Settings Settings { get; private set; } = Settings.Load();
    readonly FrameLoader loader;
    readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(180) };
    readonly DispatcherTimer live = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly List<Capture> arrived = [];
    FileSystemWatcher? watcher;

    List<Capture> all = [];
    List<Capture> scope = []; // all, or one app's when that app is open
    string? openApp;
    List<Session> sessions = [];
    List<Capture> frames = []; // what this view shows, one track
    int index = -1;
    DateTime day;
    Selection? selection;
    char track;
    long bytesUsed;
    bool ready, rebuilding, fullScreen;
    volatile bool stale;

    bool playing;
    int speed = 2;
    double owed;
    TimeSpan lastRender;
    int heldFor;

    public MainWindow()
    {
        InitializeComponent();
        loader = new FrameLoader((path, image, full) => Dispatcher.BeginInvoke(DispatcherPriority.Render, () => Decoded(path, image, full)));
        day = Today;
        SourceInitialized += (_, _) => RecorderClient.DarkTitleBar(new WindowInteropHelper(this).Handle);
        Loaded += async (_, _) => { if (!Settings.Exists) ShowPage(new FirstRunPage(this)); else if (Settings.CheckForUpdates) _ = CheckQuietly(); await Reload(); };
        Closed += (_, _) => { loader.Dispose(); watcher?.Dispose(); };

        Earlier.Click += (_, _) => Step(-1);
        Later.Click += (_, _) => Step(1);
        foreach (RadioButton view in new[] { AppsView, DayView, WeekView, AllView })
            view.Checked += (_, _) =>
            {
                if (view == AppsView) openApp = null;
                if (!ready) return;
                selection = null;
                Play(false);
                Rebuild();
            };
        UpdateButton.Click += (_, _) => ShowCard(new UpdateCard(this, update!));
        BackButton.Click += (_, _) => AppsView.IsChecked = true;
        SkipGaps.Click += (_, _) => Rebuild();
        PlayButton.Click += (_, _) => Play(!playing);
        SpeedButton.Click += (_, _) => { speed = (speed + 1) % Speeds.Length; SpeedButton.Content = Speeds[speed] + "x"; };
        FullButton.Click += (_, _) => FullScreen(!fullScreen);
        ClearButton.Click += (_, _) => Select(null);
        DeleteButton.Click += (_, _) => AskDelete();
        ExportButton.Click += (_, _) => Export();
        SettingsButton.Click += (_, _) => ShowPage(new SettingsPage(this));
        RecorderButton.Click += (_, _) => { if (RecorderClient.Status() is null) RecorderClient.Start(); else RecorderClient.Send(RecorderMessages.TogglePause); };

        Line.Scrubbed += t => { Play(false); Go(Library.Nearest(frames, t)); };
        Line.EmptyClicked += () => Select(null);
        Line.SessionClicked += s => Select(new Selection(s.App, s.Start, s.End, $"{s.App} session {s.Number}"));
        Line.AppClicked += app => Select(new Selection(app, From, To, $"{app}, {RangeName()}"));
        Line.RangeSelected += (a, b) => Select(new Selection(null, a, b, InApp($"{When(a)} to {When(b)}")));

        settle.Tick += (_, _) => { settle.Stop(); if (!playing && Current is { } c) loader.WantFull(c.PathIn(Settings.CapturesFolder)); };
        live.Tick += (_, _) => { ShowRecorder(); TakeArrived(); };
        live.Start();
        CompositionTarget.Rendering += OnRender;
        Closed += (_, _) => CompositionTarget.Rendering -= OnRender;
        PreviewKeyDown += OnKey;
        ShowRecorder();
    }

    DateTime Today => Naming.WorkDay(DateTime.Now, Settings.DayEndHour);
    Capture? Current => index >= 0 && index < frames.Count ? frames[index] : null;

    // --- Loading ---

    internal async Task Reload(bool toEnd = true)
    {
        string root = Settings.CapturesFolder;
        stale = false;
        lock (arrived) arrived.Clear();
        Watch(root);
        all = await Task.Run(() => { try { return Library.Scan(root); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; } });
        if (!ready && all.Count > 0 && Naming.WorkDay(all[^1].Time, Settings.DayEndHour) < Today) day = Naming.WorkDay(all[^1].Time, Settings.DayEndHour);
        ready = true;
        Rebuild(toEnd);
        bytesUsed = await Task.Run(() => SizeOf(root));
        ShowSelection();
    }

    static long SizeOf(string root)
    {
        try { return Directory.Exists(root) ? new DirectoryInfo(root).EnumerateFiles("*.jpg", SearchOption.AllDirectories).Sum(f => f.Length) : 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>New snapshots appear while the window is open.</summary>
    void Watch(string root)
    {
        watcher?.Dispose();
        watcher = null;
        if (!Directory.Exists(root)) return;
        watcher = new FileSystemWatcher(root, "*.jpg") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName };
        watcher.Renamed += (_, e) => { if (Library.TryParsePath(root, e.FullPath, out Capture c)) lock (arrived) arrived.Add(c); };
        watcher.Deleted += (_, _) => stale = true; // removed in Explorer
        watcher.Error += (_, _) => stale = true;
        watcher.EnableRaisingEvents = true;
    }

    void TakeArrived()
    {
        if (watcher is null && Directory.Exists(Settings.CapturesFolder)) { _ = Reload(); return; }
        if (!ready || Line.IsDragging) return;
        if (stale && !Dim.IsVisible) { _ = Reload(toEnd: false); return; }
        List<Capture> added;
        lock (arrived) { if (arrived.Count == 0) return; added = [.. arrived]; arrived.Clear(); }
        foreach (Capture c in added)
            try { bytesUsed += new FileInfo(c.PathIn(Settings.CapturesFolder)).Length; } catch (IOException) { }
        bool wasAtEnd = !playing && index == frames.Count - 1;
        all = [.. all.Concat(added).Distinct()];
        all.Sort(Library.ByTime);
        Rebuild(toEnd: wasAtEnd);
    }

    // --- View ---

    DateTime From => (WeekView.IsChecked == true ? day.AddDays(-((int)day.DayOfWeek + 6) % 7) : AllView.IsChecked == true && scope.Count > 0 ? Naming.WorkDay(scope[0].Time, Settings.DayEndHour) : day).AddHours(Settings.DayEndHour);
    DateTime To => WeekView.IsChecked == true ? From.AddDays(7) : AllView.IsChecked == true && scope.Count > 0 ? Naming.WorkDay(scope[^1].Time, Settings.DayEndHour).AddDays(1).AddHours(Settings.DayEndHour) : From.AddDays(1);

    string RangeName() => AllView.IsChecked == true ? "everything" : WeekView.IsChecked == true ? $"{Words.Date(From)} to {Words.Date(To.AddDays(-1))}" : Words.Date(day);

    string InApp(string text) => openApp is null ? text : $"{openApp}, {text}";
    string When(DateTime t) => DayView.IsChecked == true ? Words.Time(t) : $"{Words.Date(t)} {Words.Time(t)}";

    /// <summary>Everything ever recorded in one app. Day and Week then stay within that app until I go back.</summary>
    internal void OpenApp(string app)
    {
        openApp = app;
        int last = all.FindLastIndex(c => c.App == app);
        if (last >= 0) day = Naming.WorkDay(all[last].Time, Settings.DayEndHour);
        selection = null;
        AllView.IsChecked = true; // rebuilds
        Rebuild(toEnd: true);
    }

    void Step(int direction)
    {
        // Jump over days with nothing in them.
        int i = Library.LowerBound(scope, direction < 0 ? From : To);
        if (direction < 0) i--;
        if (i >= 0 && i < scope.Count) day = Naming.WorkDay(scope[i].Time, Settings.DayEndHour);
        else if (direction > 0 && day < Today) day = Today;
        else return;
        selection = null;
        Play(false);
        Rebuild(toEnd: direction < 0);
    }

    internal void Rebuild(bool toEnd = false)
    {
        if (!ready || rebuilding) return;
        rebuilding = true;
        DateTime? at = Current?.Time;
        scope = openApp is null ? all : all.FindAll(c => c.App == openApp);
        DateTime from = From, to = To;
        sessions = Sessions.Group(scope, Settings.SessionBreak, Settings.DayEndHour);
        var shown = sessions.FindAll(s => s.End >= from && s.Start < to);
        int first = Library.LowerBound(scope, from), end = Library.LowerBound(scope, to);
        List<Capture> range = scope.GetRange(first, end - first);
        ChooseTrack([.. shown.SelectMany(s => s.Tracks).Distinct().Order()]);
        frames = shown.Any(s => s.Tracks.Count > 0) ? OneTrack(range, shown) : range;

        var hours = Sessions.Hours(range, Settings.IdleLimit);
        var rows = hours.OrderByDescending(h => h.Value).Select(h => new TimelineRow(h.Key, Timeline.ColourOf(h.Key, Settings), shown.FindAll(s => s.App == h.Key), Words.Duration(h.Value))).ToList();
        bool severalDays = DayView.IsChecked != true;
        TimeMap map = SkipGaps.IsChecked == true
            ? TimeMap.WithoutGaps(shown.Select(s => (s.Start < from ? from : s.Start, s.End > to ? to : s.End)))
            : severalDays || range.Count == 0 ? TimeMap.Even(from, to)
            : TimeMap.Even(Floor(range[0].Time), Floor(range[^1].Time).AddHours(1)); // a day: just the hours used
        Line.Set(rows, map, selection, severalDays);

        bool apps = AppsView.IsChecked == true;
        DateText.Text = apps ? "Your apps" : AllView.IsChecked == true ? "Everything" : RangeName();
        Earlier.Visibility = Later.Visibility = apps || AllView.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        Earlier.IsEnabled = first > 0;
        Later.IsEnabled = end < scope.Count || day < Today;
        AppBar.Visibility = openApp is null ? Visibility.Collapsed : Visibility.Visible;
        AppText.Text = openApp;
        bool none = frames.Count == 0;
        if (apps) ShowApps();
        ShowParts();
        EmptyText.Text = all.Count == 0 ? "Nothing recorded yet" : "Nothing recorded here";
        EmptyHint.Text = all.Count == 0 ? "Open Blender, Houdini or another app you follow and start working." : "Use the arrows at the top to find other days.";
        if (none) { index = -1; Preview.Source = null; shownPath = null; Play(false); }
        else Go(toEnd || at is null ? frames.Count - 1 : Library.Nearest(frames, at.Value));
        ShowSelection();
        rebuilding = false;

        static DateTime Floor(DateTime t) => t.Date.AddHours(t.Hour);
    }

    void ShowParts()
    {
        bool apps = AppsView.IsChecked == true && all.Count > 0, none = frames.Count == 0;
        AppsArea.Visibility = Show(apps);
        Stage.Visibility = Show(!apps);
        Empty.Visibility = Show(none);
        InfoBar.Visibility = Show(!apps && !none);
        TimelineArea.Visibility = BottomBar.Visibility = Show(!apps && !none && !fullScreen);
        TopBar.Visibility = Show(!fullScreen);

        static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    }

    // --- Apps ---

    readonly Dictionary<string, AppCard> cards = [];

    /// <summary>One card per app, the latest first. Cards are kept and updated, so live snapshots don't make them flicker.</summary>
    void ShowApps()
    {
        var hours = Sessions.Hours(all, Settings.IdleLimit);
        var order = all.GroupBy(c => c.App).Select(g => (App: g.Key, Count: g.Count(), Days: g.Select(c => c.Day).Distinct().Count(), Last: g.Last())).OrderByDescending(a => a.Last.Time).ToList();
        foreach (string gone in cards.Keys.Except(order.Select(a => a.App)).ToList()) cards.Remove(gone);
        foreach (var a in order)
        {
            if (!cards.TryGetValue(a.App, out AppCard? card)) cards[a.App] = card = new AppCard(a.App, () => OpenApp(a.App));
            card.Update($"{Words.Duration(hours[a.App])}, {a.Count:N0} {(a.Count == 1 ? "frame" : "frames")}, {(a.Days == 1 ? "1 day" : a.Days + " days")}",
                $"Last recorded {Words.Date(a.Last.Time)}, {Words.Time(a.Last.Time)}", a.Last, Settings.CapturesFolder);
        }
        if (AppCards.Children.Cast<AppCard>().SequenceEqual(order.Select(a => cards[a.App]))) return;
        AppCards.Children.Clear();
        foreach (var a in order) AppCards.Children.Add(cards[a.App]);
    }

    /// <summary>For "Every window separately": keep only the chosen monitor within sessions that have several.</summary>
    List<Capture> OneTrack(List<Capture> range, List<Session> shown)
    {
        var byApp = shown.GroupBy(s => s.App).ToDictionary(g => g.Key, g => g.ToList());
        return range.FindAll(c =>
        {
            Session? s = byApp[c.App].Find(s => c.Time >= s.Start && c.Time <= s.End);
            if (s is null || s.Tracks.Count == 0) return true;
            return c.Monitor == (s.Tracks.Contains(track) ? track : s.Tracks.Min);
        });
    }

    void ChooseTrack(List<char> tracks)
    {
        Tracks.Visibility = tracks.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (tracks.Count < 2) return;
        if (!tracks.Contains(track)) track = tracks[0];
        if (TrackChoices.Children.Count == tracks.Count) return;
        TrackChoices.Children.Clear();
        foreach (char t in tracks)
        {
            var b = new RadioButton { Content = "Monitor " + t, Style = (Style)FindResource("Choice"), GroupName = "Track", IsChecked = t == track };
            b.Checked += (_, _) => { track = t; Rebuild(); };
            TrackChoices.Children.Add(b);
        }
    }

    // --- Playhead ---

    string? shownPath;

    void Go(int to, bool forward = true)
    {
        if (frames.Count == 0) return;
        index = Math.Clamp(to, 0, frames.Count - 1);
        Capture c = frames[index];
        string path = c.PathIn(Settings.CapturesFolder);
        loader.PreviewWidth = (int)Math.Clamp(Stage.ActualWidth * VisualTreeHelper.GetDpi(this).PixelsPerDip, 640, 1600);
        if (path != shownPath)
        {
            // A few frames ahead (more when playing fast), and one behind.
            var want = new List<string> { path };
            int stride = playing ? Math.Max(1, (int)Speeds[speed]) : 1;
            for (int i = 1; i <= 8; i++)
                if (index + i * stride * (forward ? 1 : -1) is var n && n >= 0 && n < frames.Count) want.Add(frames[n].PathIn(Settings.CapturesFolder));
            loader.Want(want);
            if (loader.Cached(path) is { } ready) { Preview.Source = ready; shownPath = path; }
        }
        settle.Stop();
        if (!playing) settle.Start();
        Line.MoveTo(c.Time);
        ShowInfo(c);
    }

    void Decoded(string path, BitmapSource image, bool full)
    {
        if (Current is not { } c) return;
        string now = c.PathIn(Settings.CapturesFolder);
        // Keep the old picture until the right one is ready, so there is never a blank frame.
        if (path != now || full && playing || !full && shownPath == now) return;
        Preview.Source = image;
        shownPath = path;
    }

    void ShowInfo(Capture c)
    {
        Session? s = sessions.Find(s => s.App == c.App && c.Time >= s.Start && c.Time <= s.End);
        string date = DayView.IsChecked == true ? "" : Words.Date(c.Time) + ", ";
        InfoText.Text = $"{c.App}   ·   {date}{Words.Time(c.Time)}   ·   Session {s?.Number ?? 1}";
    }

    void Play(bool on)
    {
        if (on && frames.Count == 0) return;
        if (on)
        {
            var (first, last) = PlayRange();
            if (index < first || index >= last) { Go(first); }
        }
        playing = on;
        owed = 0;
        lastRender = default;
        PlayButton.Content = on ? "\uE769" : "\uE768";
        if (!on) { settle.Stop(); settle.Start(); }
    }

    (int First, int Last) PlayRange()
    {
        if (selection is null) return (0, frames.Count - 1);
        int first = frames.FindIndex(InSelection), last = frames.FindLastIndex(InSelection);
        return first < 0 ? (0, frames.Count - 1) : (first, last);
    }

    void OnRender(object? sender, EventArgs e)
    {
        if (!playing) return;
        TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
        if (now == lastRender) return;
        if (lastRender != default) owed += Math.Min(0.1, (now - lastRender).TotalSeconds) * ExportPlan.Fps * Speeds[speed];
        lastRender = now;
        int steps = (int)owed;
        if (steps == 0) return;
        // Wait briefly for a slow image rather than skipping it.
        if (Current is { } c && shownPath != c.PathIn(Settings.CapturesFolder) && ++heldFor < 20) { owed = 1; return; }
        heldFor = 0;
        owed -= steps;
        int last = PlayRange().Last, next = index;
        while (steps-- > 0 && next < last)
            do next++; while (next < last && selection is not null && !InSelection(frames[next]));
        Go(next);
        if (next >= last) Play(false);
    }

    // --- Selection ---

    bool InSelection(Capture c) => selection is null || (selection.App is null || selection.App == c.App) && c.Time >= selection.Start && c.Time <= selection.End;
    List<Capture> SelectedFrames() => selection is null ? [.. frames] : frames.FindAll(InSelection);

    void Select(Selection? s)
    {
        selection = s;
        Play(false);
        Rebuild();
        if (s?.App is not null && Current is { } c && !InSelection(c)) Go(Math.Max(0, frames.FindIndex(InSelection)));
    }

    void ShowSelection()
    {
        int n = selection is null ? frames.Count : frames.Count(InSelection);
        string length = $"{n:N0} {(n == 1 ? "frame" : "frames")}, {Math.Max(1, n / ExportPlan.Fps)} s of video";
        SelectionText.Text = selection is null ? length : $"{selection.Label}: {length}";
        ClearButton.Visibility = DeleteButton.Visibility = selection is null ? Visibility.Collapsed : Visibility.Visible;
        ExportButton.IsEnabled = DeleteButton.IsEnabled = n > 0;
        SpaceText.Text = bytesUsed > 0 ? Words.Size(bytesUsed) + " used in total" : "";
    }

    void AskDelete()
    {
        // Every monitor's captures in the range, not only the track on screen.
        List<Capture> gone = scope.FindAll(c => c.Time >= From && c.Time < To && InSelection(c));
        ShowCard(new QuestionCard($"Delete {gone.Count:N0} captures?", $"{selection!.Label}. They go to the Recycle Bin, so you can still get them back.", "Move to Recycle Bin", async () =>
        {
            Play(false);
            string root = Settings.CapturesFolder;
            var tcs = new TaskCompletionSource<bool>();
            var thread = new Thread(() => tcs.SetResult(RecorderClient.Recycle(gone.Select(c => c.PathIn(root)))));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            bool ok = await tcs.Task;
            CloseCard();
            selection = null;
            await Reload();
            if (!ok) ShowCard(new QuestionCard("Some captures were not deleted", "Windows could not move every file. Check the captures folder.", "OK", () => { CloseCard(); return Task.CompletedTask; }, cancel: false));
        }));
    }

    // --- Updates ---

    Update? update;

    /// <summary>At opening. Being offline or signed out is not worth interrupting for.</summary>
    async Task CheckQuietly()
    {
        await Task.Delay(2000);
        try { Offer(await Updater.Check()); }
        catch (Exception e) when (e is UpdateException or System.Text.Json.JsonException or KeyNotFoundException or IOException or System.Net.Http.HttpRequestException or OperationCanceledException) { }
    }

    internal void Offer(Update? found)
    {
        update = found;
        UpdateButton.Content = $"Update to {found?.Version}";
        UpdateButton.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // --- Window ---

    internal void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    internal void ShowPage(UserControl? page)
    {
        Play(false);
        Page.Child = page;
        Page.Visibility = page is null ? Visibility.Collapsed : Visibility.Visible;
        Main.IsEnabled = page is null;
    }

    void Export()
    {
        if (Exporter.FindFfmpeg() is null) ShowCard(new FfmpegCard(this, Export));
        else ShowCard(new ExportCard(this, SelectedFrames(), selection is null ? InApp(RangeName()) : selection.Label));
    }

    internal void ShowCard(UserControl card) { Play(false); Card.Child = card; Dim.Visibility = Visibility.Visible; Main.IsEnabled = false; }
    internal void CloseCard() { Card.Child = null; Dim.Visibility = Visibility.Collapsed; Main.IsEnabled = Page.Child is null; }

    /// <summary>Saves settings and tells the Recorder. Changes apply at once.</summary>
    internal void Apply(bool reload = false)
    {
        try { Settings.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowCard(new QuestionCard("Settings were not saved", e.Message, "OK", () => { CloseCard(); return Task.CompletedTask; }, cancel: false));
            return;
        }
        RecorderClient.Send(RecorderMessages.SettingsChanged);
        if (reload) _ = Reload(); else Rebuild();
    }

    void ShowRecorder()
    {
        var status = RecorderClient.Status();
        string app = status is { App: >= 0 } s && s.App < Settings.Apps.Count ? Settings.Apps[s.App].Name : "";
        (RecorderText.Text, string tip) = status?.State switch
        {
            null => ("Recorder is off", "Click to start it"),
            RecorderState.Recording => ("Recording " + app, "Click to pause"),
            RecorderState.Paused => ("Paused", "Click to resume"),
            RecorderState.Error => ("Not recording: check disk space and folder", "Click to pause"),
            _ => ("Ready", "Records when an app you follow is in front. Click to pause."),
        };
        RecorderButton.ToolTip = tip;
        RecorderDot.Fill = status?.State == RecorderState.Recording ? (Brush)FindResource("Accent") : (Brush)FindResource("Muted");
        RecorderDot.Opacity = status is null ? 0.4 : 1;
    }

    WindowState before;
    internal void FullScreen(bool on)
    {
        if (on && frames.Count == 0) return;
        fullScreen = on;
        ShowParts();
        Main.Margin = on ? new Thickness(0) : new Thickness(24, 12, 24, 18);
        InfoBar.Margin = on ? new Thickness(20, 6, 20, 6) : new Thickness(0, 10, 0, 10);
        if (on)
        {
            before = WindowState;
            WindowState = WindowState.Normal; // a maximized window would stop at the taskbar
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else { WindowStyle = WindowStyle.SingleBorderWindow; WindowState = before; }
        FullButton.Content = on ? "\uE73F" : "\uE740";
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (Dim.IsVisible) { if (Card.Child is not (ExportCard { IsBusy: true } or UpdateCard { IsBusy: true } or FfmpegCard { IsBusy: true })) CloseCard(); }
            else if (Page.Child is SettingsPage) ShowPage(null);
            else if (fullScreen) FullScreen(false);
            else if (selection is not null) Select(null);
            else if (openApp is not null) AppsView.IsChecked = true;
            else return;
            e.Handled = true;
            return;
        }
        if (Page.IsVisible || Dim.IsVisible || !ready || AppsView.IsChecked == true) return;
        switch (e.Key)
        {
            case Key.Left: Play(false); Go(index - 1, forward: false); break;
            case Key.Right: Play(false); Go(index + 1); break;
            case Key.Home: Play(false); Go(0); break;
            case Key.End: Play(false); Go(frames.Count - 1); break;
            case Key.Space: Play(!playing); break;
            case Key.F or Key.F11: FullScreen(!fullScreen); break;
            default: return;
        }
        e.Handled = true;
    }

    internal static void OpenFolder(string path, bool selectFile = false)
    {
        if (!selectFile) Directory.CreateDirectory(path);
        Process.Start("explorer.exe", selectFile ? $"/select,\"{path}\"" : $"\"{path}\"")?.Dispose();
    }
}
