using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

/// <summary>Shown once, before anything is recorded: the apps found, the folder, and Start.</summary>
sealed class FirstRunPage : UserControl
{
    public FirstRunPage(MainWindow window)
    {
        Settings s = window.Settings;
        var apps = new StackPanel();
        apps.Children.Add(Ui.Text("Looking for your apps...", "Quiet"));
        TextBlock folder = Ui.Text(s.CapturesFolder);
        TextBlock problem = Ui.Text("", "Note", new Thickness(0, 12, 0, 0));
        Button start = Ui.Button("Start", () =>
        {
            try
            {
                Directory.CreateDirectory(s.CapturesFolder);
                string test = Path.Combine(s.CapturesFolder, ".worklapse-test");
                File.WriteAllText(test, "");
                File.Delete(test);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problem.Text = "Windows won't let WorkLapse save there. If Controlled Folder Access is on, allow WorkLapse in Windows Security, or choose a folder outside Pictures, Documents and Desktop.";
                return;
            }
            window.Apply(reload: true);
            window.ShowPage(null);
            if (RecorderClient.Status() is null && !RecorderClient.Start()) window.ShowCard(new QuestionCard("The recorder is missing", "WorkLapse.exe should be in the same folder as this program.", "OK", () => { window.CloseCard(); return Task.CompletedTask; }, cancel: false));
        }, "Main");
        start.HorizontalAlignment = HorizontalAlignment.Left;
        start.Margin = new Thickness(0, 28, 0, 0);

        StackPanel page = Ui.Stack(
            Ui.Text("We found these apps", "Title"),
            Ui.Text("WorkLapse takes a quiet snapshot of your screen every 10 seconds, only while one of them is in front. Everything stays on this PC.", "Note", new Thickness(0, 8, 0, 16)),
            apps,
            Ui.Text("Captures folder", "Heading"),
            Ui.Row(folder, Ui.Button("Change", () => { if (Ui.PickFolder(s.CapturesFolder) is { } f) folder.Text = s.CapturesFolder = f; })),
            problem, start,
            Ui.Text("Look for the round icon by the clock. If you don't see it, click ^ and drag it out. It shows a dot while recording.", "Note", new Thickness(0, 20, 0, 0)));
        page.VerticalAlignment = VerticalAlignment.Center;
        Content = Ui.Page(page);
        page.MaxWidth = 460;

        Loaded += async (_, _) =>
        {
            HashSet<string> found = await Task.Run(() => AppFinder.FindInstalled([.. s.Apps]));
            apps.Children.Clear();
            foreach (AppEntry a in s.Apps.Where(a => found.Contains(a.Name))) apps.Children.Add(Ui.Switch(a.Name, a.Enabled, on => a.Enabled = on));
            if (found.Count == 0) apps.Children.Add(Ui.Text("None yet. Popular creative apps are recorded when you open them, and you can add others in Settings.", "Note"));
        };
    }
}

sealed class SettingsPage : UserControl
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    readonly MainWindow window;
    readonly StackPanel apps = new();
    readonly TextBlock appNote = Ui.Text("", "Note", new Thickness(0, 10, 0, 0));
    HashSet<string>? installed;
    bool showAll;

    Settings S => window.Settings;

    public SettingsPage(MainWindow window)
    {
        this.window = window;
        // Stays in place while the page scrolls, so there is always a way back.
        Button back = Ui.Button("\uE72B", () => window.ShowPage(null), "Icon");
        back.ToolTip = "Back (Esc)";
        back.Margin = new Thickness(0, 0, 6, 0);
        System.Windows.Automation.AutomationProperties.SetName(back, "Back");
        TextBlock title = Ui.Text("Settings", "Title");
        title.VerticalAlignment = VerticalAlignment.Center;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 12, 24, 4) };
        header.Children.Add(back);
        header.Children.Add(title);
        DockPanel.SetDock(header, Dock.Top);

        TextBlock folder = Ui.Text(S.CapturesFolder);
        folder.ToolTip = S.CapturesFolder;
        var folderButtons = new StackPanel { Orientation = Orientation.Horizontal };
        folderButtons.Children.Add(Ui.Button("Open", () => MainWindow.OpenFolder(S.CapturesFolder), "Plain"));
        folderButtons.Children.Add(Ui.Button("Change", () =>
        {
            if (Ui.PickFolder(S.CapturesFolder) is not { } f) return;
            folder.Text = S.CapturesFolder = f;
            window.Apply(reload: true);
        }));
        DockPanel folderRow = Ui.Row(folder, folderButtons, "Changing this doesn't move captures you already have.");

        Border detail = null!;
        TextBox custom = Number(S.IntervalSeconds, 1, 3600, v => { S.IntervalSeconds = v; Ui.Mark(detail, v); });
        detail = Ui.Choices([("Light, 30 s", 30d), ("Normal, 10 s", 10d), ("Detailed, 5 s", 5d)], S.IntervalSeconds, v => { S.IntervalSeconds = v; custom.Text = Plain(v); window.Apply(); });

        ScrollViewer page = Ui.Page(Ui.Stack(
            Ui.Text("Apps", "Heading"), apps, appNote,
            Ui.Text("Snapshots", "Heading"),
            Ui.Row("How often", detail),
            Ui.Row("Your own time, in seconds", custom),
            Ui.Row("Image size", Ui.Choices([("Full", 0), ("1440p", 1440), ("1080p", 1080), ("720p", 720)], S.MaxHeight, v => { S.MaxHeight = v; window.Apply(); }),
                "Smaller images use less space. A smaller monitor keeps its own size."),
            Ui.Row("Which screen", Ui.Choices([("Follow me", ScreenMode.FollowMe), ("Main window", ScreenMode.MainWindow), ("Every window", ScreenMode.EveryWindow)], S.Screen, v => { S.Screen = v; window.Apply(); }),
                "The whole monitor is recorded, so notifications and other visible windows can appear."),
            Ui.Text("Captures folder", "Heading"), folderRow,
            Ui.Text("General", "Heading"),
            Ui.Switch("Start with Windows", StartsWithWindows, SetStartWithWindows),
            Ui.Switch("Sounds when a timelapse starts and ends", S.Sounds, on => { S.Sounds = on; window.Apply(); }),
            Ui.Text("Updates", "Heading"), Updates(),
            new Expander { Header = "Advanced", Margin = new Thickness(0, 28, 0, 0), Content = Advanced() }));
        var layout = new DockPanel();
        layout.Children.Add(header);
        layout.Children.Add(page);
        Content = layout;
        Loaded += async (_, _) => { ShowApps(); installed ??= await Task.Run(() => AppFinder.FindInstalled([.. S.Apps])); ShowApps(); };
    }

    StackPanel Updates()
    {
        TextBlock result = Ui.Text("Updates come from GitHub. Nothing else in WorkLapse uses the internet.", "Note");
        Button check = null!, signIn = null!;
        check = Ui.Button("Check for updates", () => _ = Check());
        signIn = Ui.Button("Sign in", () => _ = SignIn());
        signIn.Margin = new Thickness(0, 0, 8, 0);
        signIn.Visibility = Visibility.Collapsed;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(signIn);
        buttons.Children.Add(check);
        return Ui.Stack(
            Ui.Row($"Version {Updater.Current}", buttons), result,
            Ui.Switch("Check when WorkLapse opens", S.CheckForUpdates, on => { S.CheckForUpdates = on; window.Apply(); }));

        async Task Check()
        {
            check.IsEnabled = false;
            result.Text = "Checking...";
            try
            {
                Update? found = await Updater.Check();
                window.Offer(found);
                result.Text = found is null ? "You have the newest version." : $"Version {found.Version} is ready.";
                signIn.Visibility = Visibility.Collapsed;
                if (found is not null && IsVisible) window.ShowCard(new UpdateCard(window, found));
            }
            catch (UpdateException e) { result.Text = e.Message; signIn.Visibility = e.SignIn ? Visibility.Visible : Visibility.Collapsed; }
            catch (Exception e) when (e is System.Text.Json.JsonException or KeyNotFoundException or IOException or System.Net.Http.HttpRequestException or OperationCanceledException) { result.Text = "Checking didn't work. " + e.Message; }
            check.IsEnabled = true;
        }

        async Task SignIn()
        {
            signIn.IsEnabled = false;
            result.Text = "Finish signing in on GitHub's page in your browser.";
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            bool ok = false;
            try { ok = await Updater.OpenSignIn(limit.Token); result.Text = "You weren't signed in. Please try again."; }
            catch (UpdateException e) { result.Text = e.Message; }
            signIn.IsEnabled = true;
            if (ok) await Check();
        }
    }

    StackPanel Advanced()
    {
        TextBox dayEnd = Ui.Input(Hour(S.DayEndHour), 90, text =>
        {
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t) && t.Hour <= 12) { S.DayEndHour = t.Hour; window.Apply(); }
            return Hour(S.DayEndHour);
        });
        TextBox hotkey = Ui.Input(S.Hotkey, 130, text => { if (Hotkey.Parse(text) is not null) { S.Hotkey = text; window.Apply(); } return S.Hotkey; });
        var renders = new StackPanel();
        foreach (AppEntry a in S.Apps.Where(a => a.Enabled && (a.RecordWhileIdle || a.Name is "Blender" or "Houdini" or "After Effects" or "DaVinci Resolve" or "Cinema 4D" or "Nuke")))
            renders.Children.Add(Ui.Switch(a.Name, a.RecordWhileIdle, on => { a.RecordWhileIdle = on; window.Apply(); }));
        return Ui.Stack(
            Ui.Row("Stop after this many minutes without input", Number(S.IdleMinutes, 0.25, 240, v => S.IdleMinutes = v)),
            Ui.Row("A break this long starts a new session (minutes)", Number(S.SessionBreakMinutes, 1, 720, v => S.SessionBreakMinutes = v)),
            Ui.Row("A work day ends at", dayEnd, "Applies to new captures and to how days are shown."),
            Ui.Row("JPEG quality (40 to 100)", Number(S.JpegQuality, 40, 100, v => S.JpegQuality = (int)v)),
            Ui.Row("Pause and resume shortcut", hotkey),
            Ui.Switch("Skip a snapshot when nothing changed", S.SkipUnchanged, on => { S.SkipUnchanged = on; window.Apply(); }),
            Ui.Text("Keep recording without input, for renders and sims", "Heading"), renders);

        static string Hour(int h) => Words.Hour(DateTime.Today.AddHours(h));
    }

    TextBox Number(double value, double min, double max, Action<double> set) => Ui.Input(Plain(value), 90, text =>
    {
        if (double.TryParse(text, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v)) { value = Math.Clamp(v, min, max); set(value); window.Apply(); }
        return Plain(value);
    });

    static string Plain(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    void ShowApps()
    {
        apps.Children.Clear();
        var known = AppPresets.Create().Select(p => p.Name).ToHashSet();
        bool First(AppEntry a) => installed is null || installed.Contains(a.Name) || !known.Contains(a.Name);
        foreach (AppEntry a in S.Apps.Where(First)) Add(a);
        if (showAll) foreach (AppEntry a in S.Apps.Where(a => !First(a))) Add(a);

        Button file = Ui.Button("Add an app or shortcut...", ChooseFile);
        Button add = Ui.Button("Add an open app...", () => { });
        add.Margin = new Thickness(8, 0, 0, 0);
        add.Click += (_, _) => { ContextMenu menu = OpenApps(); menu.PlacementTarget = add; menu.IsOpen = true; };
        Button all = Ui.Button(showAll ? "Show installed only" : "Show all", () => { showAll = !showAll; ShowApps(); }, "Plain");
        all.Margin = new Thickness(8, 0, 0, 0);
        StackPanel buttons = Ui.Buttons(file, add, all);
        buttons.HorizontalAlignment = HorizontalAlignment.Left;
        buttons.Margin = new Thickness(0, 10, 0, 0);
        apps.Children.Add(buttons);

        void Add(AppEntry a)
        {
            CheckBox on = Ui.Switch(a.Name, a.Enabled, v => { a.Enabled = v; window.Apply(); });
            if (known.Contains(a.Name)) { apps.Children.Add(on); return; }
            Button remove = Ui.Button("Remove", () => { S.Apps.Remove(a); window.Apply(); ShowApps(); appNote.Text = $"{a.Name} was removed. Its captures are still there."; }, "Plain");
            remove.Foreground = (System.Windows.Media.Brush)FindResource("Muted");
            DockPanel.SetDock(remove, Dock.Right);
            var row = new DockPanel();
            row.Children.Add(remove);
            row.Children.Add(on);
            apps.Children.Add(row);
        }
    }

    ContextMenu OpenApps()
    {
        var menu = new ContextMenu();
        foreach (var (name, exe) in AppFinder.Running(S))
        {
            var i = new MenuItem { Header = $"{name}  ({exe})".Replace("_", "__") };
            i.Click += (_, _) => AddApp(name, exe);
            menu.Items.Add(i);
        }
        if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = "No other apps are open", IsEnabled = false });
        return menu;
    }

    void ChooseFile()
    {
        var d = new OpenFileDialog { Title = "Choose an app or its shortcut", Filter = "Apps and shortcuts|*.exe;*.lnk", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) };
        if (d.ShowDialog(window) == true) AddFile(d.FileName);
    }

    /// <summary>Takes an .exe or a shortcut to one.</summary>
    internal void AddFile(string path)
    {
        if (AppFinder.TargetOf(path) is not { } exe)
        {
            appNote.Text = $"{Path.GetFileNameWithoutExtension(path)} doesn't lead to a program WorkLapse can recognise. Open the app, then use \"Add an open app\".";
            return;
        }
        string? described = null;
        try { described = FileVersionInfo.GetVersionInfo(exe).FileDescription?.Trim(); } catch (IOException) { }
        AddApp(described is { Length: > 1 and < 40 } ? described : Path.GetFileNameWithoutExtension(path), Path.GetFileName(exe));
    }

    void AddApp(string name, string exe)
    {
        AppEntry? app = S.Apps.Find(a => AppPresets.IsMatch(a, exe));
        if (app is not null)
        {
            appNote.Text = $"{app.Name} is in the list and switched on.";
            app.Enabled = true;
            installed?.Add(app.Name);
        }
        else
        {
            string unique = name;
            for (int i = 2; S.Apps.Any(a => a.Name.Equals(unique, StringComparison.OrdinalIgnoreCase)); i++) unique = $"{name} {i}";
            S.Apps.Add(new AppEntry { Name = unique, Exes = [exe] });
            appNote.Text = $"{unique} was added and records when {exe} is in front. If it doesn't, that file may only be a launcher: open the app and use \"Add an open app\".";
        }
        window.Apply();
        ShowApps();
    }

    static bool StartsWithWindows { get { using RegistryKey? k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("WorkLapse") is not null; } }

    static void SetStartWithWindows(bool on)
    {
        using RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue("WorkLapse", $"\"{RecorderClient.Exe}\" --background"); else k.DeleteValue("WorkLapse", false);
    }
}

sealed class ExportCard : UserControl
{
    readonly MainWindow window;
    readonly List<Capture> frames;
    readonly string label;
    readonly TextBlock summary = Ui.Text("", "Note", new Thickness(0, 20, 0, 0));
    readonly StackPanel body = new();
    double? seconds;
    ExportShape shape = ExportShape.Original;
    ExportSplit split = ExportSplit.OneVideo;
    CancellationTokenSource? cancel;

    public bool IsBusy => cancel is not null;

    public ExportCard(MainWindow window, List<Capture> frames, string label)
    {
        (this.window, this.frames, this.label) = (window, frames, label);
        Content = body;
        ShowForm();
    }

    void ShowForm()
    {
        body.Children.Clear();
        string? ffmpeg = Exporter.FindFfmpeg();
        if (ffmpeg is null)
        {
            body.Children.Add(Ui.Text("Export needs FFmpeg", "Title"));
            body.Children.Add(Ui.Text("FFmpeg is a free video tool and wasn't found on this PC. Install it from ffmpeg.org, or put ffmpeg.exe in the WorkLapse folder, then try again.", "Note", new Thickness(0, 10, 0, 0)));
            body.Children.Add(Ui.Buttons(Ui.Button("Close", window.CloseCard)));
            return;
        }
        TextBox custom = Ui.Input("", 64, text =>
        {
            if (!double.TryParse(text, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v)) return "";
            seconds = Math.Clamp(v, 1, 3600);
            Summarise();
            return seconds.Value.ToString("0.#", CultureInfo.InvariantCulture);
        });
        custom.ToolTip = "Your own length in seconds";
        Border lengths = Ui.Choices<double>([("Natural", 0), ("15 s", 15), ("30 s", 30), ("60 s", 60)], seconds ?? 0, v => { seconds = v == 0 ? null : v; custom.Text = ""; Summarise(); });
        var length = new StackPanel { Orientation = Orientation.Horizontal };
        length.Children.Add(lengths);
        custom.Margin = new Thickness(8, 0, 0, 0);
        length.Children.Add(custom);
        length.Children.Add(Ui.Text("s", "Quiet", new Thickness(6, 0, 0, 0)));
        ((FrameworkElement)length.Children[2]).VerticalAlignment = VerticalAlignment.Center;

        body.Children.Add(Ui.Text("Export", "Title"));
        body.Children.Add(Ui.Text(char.ToUpperInvariant(label[0]) + label[1..], "Quiet", new Thickness(0, 4, 0, 16)));
        body.Children.Add(Ui.Row("Length", length));
        body.Children.Add(Ui.Row("Shape", Ui.Choices([("Original", ExportShape.Original), ("1080p", ExportShape.Hd1080), ("Vertical", ExportShape.Vertical)], shape, v => { shape = v; Summarise(); })));
        body.Children.Add(Ui.Row("Make", Ui.Choices([("One video", ExportSplit.OneVideo), ("One per app", ExportSplit.PerApp), ("One per session", ExportSplit.PerSession)], split, v => { split = v; Summarise(); })));
        body.Children.Add(summary);
        Button no = Ui.Button("Cancel", window.CloseCard, "Plain");
        no.Margin = new Thickness(0, 0, 8, 0);
        body.Children.Add(Ui.Buttons(no, Ui.Button("Export", () => _ = Run(ffmpeg), "Main")));
        Summarise();
    }

    internal List<ExportJob> Jobs()
    {
        string root = window.Settings.CapturesFolder;
        List<string> Paths(IEnumerable<Capture> c) => [.. c.Select(x => x.PathIn(root))];
        string date = frames.Count > 0 ? frames[0].Day : "";
        return split switch
        {
            ExportSplit.PerApp => [.. frames.GroupBy(f => f.App).Select(g => new ExportJob($"WorkLapse {g.Key} {date}", Paths(g)))],
            ExportSplit.PerSession => [.. Sessions.Group(frames, window.Settings.SessionBreak, window.Settings.DayEndHour).Select(s =>
                new ExportJob($"WorkLapse {s.App} {s.Start:yyyy-MM-dd} {Words.Time(s.Start).Replace(':', '.')}", Paths(frames.Where(f => f.App == s.App && f.Time >= s.Start && f.Time <= s.End))))],
            _ => [new ExportJob($"WorkLapse {(frames.Select(f => f.App).Distinct().Count() == 1 ? frames[0].App + " " : "")}{date}", Paths(frames))],
        };
    }

    void Summarise()
    {
        List<ExportJob> jobs = Jobs();
        string each = seconds is { } s ? $"{s:0.#} s each" : $"{Math.Max(1, jobs.Sum(j => j.Frames.Count) / ExportPlan.Fps)} s in total";
        string text = jobs.Count == 1 ? $"1 video, {(seconds is { } o ? $"{o:0.#}" : Math.Max(1, frames.Count / ExportPlan.Fps))} s, from {frames.Count:N0} frames." : $"{jobs.Count} videos, {each}.";
        List<string> open = window.Settings.Apps.Where(a => a.Enabled && a.Exes.Any(e => !e.Contains('*') && Process.GetProcessesByName(Path.GetFileNameWithoutExtension(e)).Length > 0)).Select(a => a.Name).ToList();
        if (open.Count > 0) text += $" {string.Join(" and ", open)} {(open.Count == 1 ? "is" : "are")} open and may slow down while this runs.";
        summary.Text = text;
    }

    async Task Run(string ffmpeg)
    {
        List<ExportJob> jobs = Jobs();
        body.Children.Clear();
        TextBlock text = Ui.Text("", "Quiet", new Thickness(0, 10, 0, 14));
        var bar = new ProgressBar { Maximum = 1 };
        body.Children.Add(Ui.Text("Exporting", "Title"));
        body.Children.Add(text);
        body.Children.Add(bar);
        cancel = new CancellationTokenSource();
        CancellationToken token = cancel.Token;
        body.Children.Add(Ui.Buttons(Ui.Button("Cancel", cancel.Cancel)));
        var progress = new Progress<(double Done, string Text)>(p => { bar.Value = p.Done; text.Text = p.Text; });
        void OnClosed(object? s, EventArgs e) => cancel?.Cancel();
        window.Closed += OnClosed;
        try
        {
            var (w, h) = await Task.Run(() => Exporter.LargestSize(frames, window.Settings.CapturesFolder));
            (w, h) = ExportPlan.Size(shape, w, h);
            List<string> files = await Task.Run(() => Exporter.Run(ffmpeg, jobs, seconds, w, h, progress, token));
            Finish("Done", files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} videos saved.", files[0]);
        }
        catch (OperationCanceledException) { cancel = null; ShowForm(); }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Finish("Export didn't work", e.Message, null); }
        finally { cancel = null; window.Closed -= OnClosed; }
    }

    void Finish(string title, string text, string? file)
    {
        body.Children.Clear();
        body.Children.Add(Ui.Text(title, "Title"));
        body.Children.Add(Ui.Text(text, "Note", new Thickness(0, 10, 0, 0)));
        Button close = Ui.Button("Close", window.CloseCard, "Plain");
        close.Margin = new Thickness(0, 0, 8, 0);
        body.Children.Add(file is null ? Ui.Buttons(close) : Ui.Buttons(close, Ui.Button("Show in folder", () => MainWindow.OpenFolder(file, selectFile: true), "Main")));
    }
}
