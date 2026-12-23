using System.Net;
using System.Net.Http;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WorkLapse.Core;
using WorkLapse.Viewer;

// Opens the Viewer far off screen, without taking focus, and checks and photographs it with sample captures.
// Usage: WorkLapse.ViewerShots <data folder> <folder with .jpg captures> <output folder> [export|features|update|real-update]
// Run it with the published app's settings, or it can pass while the app crashes:
//   dotnet exec --runtimeconfig <App>\WorkLapse.Viewer.runtimeconfig.json WorkLapse.ViewerShots.dll ...
static partial class Shots
{
    static string output = "";

    [STAThread]
    static int Main(string[] args)
    {
        Environment.SetEnvironmentVariable("WORKLAPSE_DATA", args[0]);
        output = args[2];
        Directory.CreateDirectory(output);
        Directory.CreateDirectory(args[0]);
        bool export = args.Contains("export");
        // Not the real App class: it opens its normal, visible window as soon as messages are handled.
        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/WorkLapse.Viewer;component/Theme.xaml", UriKind.Relative) });
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); // what a real click has
        try
        {
            if (export) Export(args[1]); else if (args.Contains("features")) Features(args[1]); else if (args.Contains("update")) Updates(); else if (args.Contains("showcase")) Showcase(); else if (args.Contains("ffmpeg")) Ffmpeg(args[1], false); else if (args.Contains("real-ffmpeg")) Ffmpeg(args[1], true); else if (args.Contains("real-update")) RealUpdate(); else Pictures(args[1]);
            Console.WriteLine("done");
            return 0;
        }
        catch (Exception e) { Console.WriteLine("FAIL " + e); return 1; }
    }

    static MainWindow Open(double w = 1240, double h = 820)
    {
        var window = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = 0, ShowActivated = false, ShowInTaskbar = false, Width = w, Height = h };
        window.Show();
        return window;
    }

    static void Pictures(string source)
    {
        File.Delete(AppPaths.SettingsFile);
        MainWindow first = Open();
        Wait(2500);
        Shot(first, "1-first-run");
        first.Close();

        Sample(source);
        new Settings { Sounds = false, CheckForUpdates = false }.Repaired().Save();
        var clock = Stopwatch.StartNew();
        MainWindow w = Open();
        Until(() => Find<Image>(w, "Preview").Source is not null, 5000);
        Console.WriteLine($"open to first picture: {clock.ElapsedMilliseconds} ms");
        Wait(600);
        Shot(w, "2-day");
        Shot(w, "2-day-150", 1.5);

        // Scrub across the day the way a drag does, and see how long each picture takes.
        var line = Find<Timeline>(w, "Line");
        var times = new List<double>();
        var image = Find<Image>(w, "Preview");
        for (int i = 0; i <= 60; i++)
        {
            object? old = image.Source;
            clock.Restart();
            Raise(line, "Scrubbed", DateTime.Today.AddHours(9.3 + i * 0.11));
            Until(() => image.Source != old, 400);
            times.Add(clock.Elapsed.TotalMilliseconds);
            if (image.Source is null) throw new Exception("blank frame while scrubbing");
        }
        times.Sort();
        Console.WriteLine($"scrub jump to picture: median {times[30]:0} ms, 95% {times[57]:0} ms");
        Console.WriteLine($"memory: {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB private");

        Session s = Sessions.Group(Library.Scan(AppPaths.DefaultCaptures), TimeSpan.FromMinutes(15), 4).First(s => s.App == "Blender" && s.Start.Date == DateTime.Today);
        Raise(line, "SessionClicked", s);
        Wait(500);
        Shot(w, "3-session");
        Click(w, "ExportButton");
        Wait(300);
        Shot(w, "4-export");
        w.CloseCard();
        Click(w, "DeleteButton");
        Wait(200);
        Shot(w, "5-delete");
        w.CloseCard();
        Click(w, "ClearButton");
        Find<CheckBox>(w, "SkipGaps").IsChecked = false;
        w.Rebuild();
        Wait(300);
        Shot(w, "6-with-gaps");
        Find<CheckBox>(w, "SkipGaps").IsChecked = true;
        Find<RadioButton>(w, "WeekView").IsChecked = true;
        Wait(500);
        Shot(w, "7-week");
        Find<RadioButton>(w, "AllView").IsChecked = true;
        Wait(300);
        Shot(w, "8-all");
        Find<RadioButton>(w, "DayView").IsChecked = true;

        // Playback: about 30 frames in a second.
        var info = Find<TextBlock>(w, "InfoText");
        typeof(MainWindow).GetMethod("Go", BindingFlags)!.Invoke(w, [0, true]);
        Wait(300);
        int before = (int)typeof(MainWindow).GetField("index", BindingFlags)!.GetValue(w)!;
        Click(w, "PlayButton");
        Wait(2000);
        int after = (int)typeof(MainWindow).GetField("index", BindingFlags)!.GetValue(w)!;
        Click(w, "PlayButton");
        Console.WriteLine($"played {after - before} frames in 2 s (60 expected)");

        // A new capture arriving while open.
        int count = Count(w);
        string dir = Path.Combine(AppPaths.DefaultCaptures, Naming.DayFolder(DateTime.Now, 4), "Houdini"), path = Path.Combine(dir, Naming.FileName(DateTime.Now, 'A'));
        Directory.CreateDirectory(dir);
        File.Copy(Directory.GetFiles(source, "*.jpg")[0], path + ".tmp");
        File.Move(path + ".tmp", path);
        Wait(2500);
        Console.WriteLine($"live update: {Count(w) - count} new capture shown");

        w.Width = 1100; w.Height = 700;
        w.ShowPage(new SettingsPage(w));
        Wait(2500);
        Shot(w, "9-settings");
        ScrollViewer page = SettingsScroll(w);
        ((StackPanel)page.Content).Children.OfType<Expander>().Single().IsExpanded = true;
        Wait(100);
        page.ScrollToEnd();
        Wait(200);
        Shot(w, "10-advanced");
        w.ShowPage(null);
        Wait(200);
        Shot(w, "11-small");
        w.Close();
    }

    static ScrollViewer SettingsScroll(MainWindow w) => ((DockPanel)((UserControl)Find<Border>(w, "Page").Child).Content).Children.OfType<ScrollViewer>().Single();

    static IEnumerable<T> Inside<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (T deeper in Inside<T>(child)) yield return deeper;
        }
    }

    static int failed;
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) failed++; }

    /// <summary>Uses the window the way a person does: apps, back, settings, adding an app, full screen.</summary>
    static void Features(string source)
    {
        Sample(source);
        new Settings { Sounds = false, CheckForUpdates = false }.Repaired().Save();
        MainWindow w = Open();
        Until(() => Find<Image>(w, "Preview").Source is not null, 5000);
        bool Seen(string name) => Find<FrameworkElement>(w, name).IsVisible;
        List<Capture> Shown() => (List<Capture>)typeof(MainWindow).GetField("frames", BindingFlags)!.GetValue(w)!;
        void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Key(System.Windows.Input.Key k) => w.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, k) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });

        // Apps, one app, and back
        Find<RadioButton>(w, "AppsView").IsChecked = true;
        Wait(900);
        Shot(w, "a-apps");
        var cards = Find<WrapPanel>(w, "AppCards").Children.Cast<AppCard>().ToList();
        Check("Apps shows a card for each app", cards.Count == 4 && Seen("AppsArea") && !Seen("Stage") && !Seen("BottomBar"));
        Press(cards.Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "Houdini"));
        Wait(700);
        Shot(w, "b-one-app");
        Check("opening an app shows only its frames, over all days", Shown().Count > 0 && Shown().All(c => c.App == "Houdini") && Shown().Select(c => c.Day).Distinct().Count() == 2 && Seen("BackButton") && !Seen("AppsArea"));
        Find<RadioButton>(w, "DayView").IsChecked = true;
        Wait(200);
        Shot(w, "c-one-app-day");
        Check("Day stays inside the app", Shown().Count > 0 && Shown().All(c => c.App == "Houdini") && Shown().Select(c => c.Day).Distinct().Count() == 1);
        Click(w, "Earlier"); Wait(100);
        Check("earlier day stays inside the app", Shown().All(c => c.App == "Houdini" && c.Time < DateTime.Today.AddHours(4)));
        Raise(Find<Timeline>(w, "Line"), "RangeSelected", DateTime.Today.AddDays(-1).AddHours(21), DateTime.Today.AddDays(-1).AddHours(22));
        Wait(100);
        Check("a range inside an app names the app: " + Find<TextBlock>(w, "SelectionText").Text, Find<TextBlock>(w, "SelectionText").Text.StartsWith("Houdini"));
        Key(System.Windows.Input.Key.Escape); Key(System.Windows.Input.Key.Escape); Wait(100);
        Check("Esc clears the selection, then goes back to Apps", Seen("AppsArea") && !Seen("BackButton"));
        Press(cards[0]); Wait(100); Click(w, "BackButton"); Wait(100);
        Check("the back button returns to Apps", Seen("AppsArea"));
        Find<RadioButton>(w, "DayView").IsChecked = true;
        Wait(200);
        Check("Day from Apps shows every app again", Shown().Select(c => c.App).Distinct().Count() > 1);

        // Full screen must survive a new snapshot
        w.FullScreen(true); w.Rebuild(); Wait(100);
        Check("full screen stays clean when a snapshot arrives", !Seen("TimelineArea") && !Seen("BottomBar") && !Seen("TopBar") && Seen("Stage"));
        w.FullScreen(false); Wait(100);
        Check("leaving full screen brings everything back", Seen("TimelineArea") && Seen("BottomBar") && Seen("TopBar"));

        // Captures deleted in Explorer
        int before = Count(w);
        Capture victim = Shown()[0];
        File.Delete(victim.PathIn(AppPaths.DefaultCaptures));
        Until(() => Count(w) == before - 1, 4000);
        Check("a capture deleted in Explorer leaves the timeline", Count(w) == before - 1);

        // Settings, through the real button
        Click(w, "SettingsButton");
        Wait(1500);
        Shot(w, "d-settings");
        var page = (SettingsPage)Find<Border>(w, "Page").Child;
        Check("Settings opens and stays open", Seen("Page") && w.IsLoaded);
        foreach (Expander e in Inside<Expander>(page)) e.IsExpanded = true;
        Wait(200);
        RadioButton Choice(string text) => Inside<RadioButton>(page).Single(b => (string)b.Content == text);
        void Choose(string text) { RadioButton b = Choice(text); b.IsChecked = true; b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        Choose("1080p");
        Check("image size is saved", Settings.Load().MaxHeight == 1080);
        Choose("Detailed, 5 s");
        Check("how often is saved", Settings.Load().IntervalSeconds == 5);
        TextBox own = Inside<TextBox>(page).First();
        Check("the box shows the choice", own.Text == "5");
        own.Text = "20";
        own.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(w)!, 0, System.Windows.Input.Key.Enter) { RoutedEvent = UIElement.KeyDownEvent });
        Check("your own time is saved and no preset stays marked", Settings.Load().IntervalSeconds == 20 && Choice("Detailed, 5 s").IsChecked != true && Choice("Normal, 10 s").IsChecked != true);
        foreach (string mode in new[] { "Main window", "Every window", "Follow me" }) Choose(mode);
        Check("which screen is saved", Settings.Load().Screen == ScreenMode.FollowMe);

        // Adding apps
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), link = Path.Combine(output, "My Editor.lnk"), bad = Path.Combine(output, "Some Text.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic l = shell.CreateShortcut(link); l.TargetPath = Path.Combine(windows, "notepad.exe"); l.Save();
        l = shell.CreateShortcut(bad); l.TargetPath = Path.Combine(windows, "win.ini"); l.Save();
        page.AddFile(link);
        Wait(200);
        AppEntry? added = Settings.Load().Match("NOTEPAD.EXE");
        Check($"a shortcut adds its app ({added?.Name})", added is not null);
        page.AddFile(Path.Combine(windows, "regedit.exe"));
        Check("an .exe adds its app", Settings.Load().Match("regedit.exe") is not null);
        int apps = Settings.Load().Apps.Count;
        page.AddFile(link); page.AddFile(bad);
        Check("the same app twice, or a shortcut to a document, adds nothing", Settings.Load().Apps.Count == apps);
        Wait(200);
        SettingsScroll(w).ScrollToTop(); Wait(100);
        Shot(w, "e-added");
        Press(Inside<Button>(page).First(b => b.Content as string == "Remove")); Wait(100);
        Check("Remove takes out an added app", Settings.Load().Apps.Count == apps - 1);
        var menu = (ContextMenu)typeof(SettingsPage).GetMethod("OpenApps", BindingFlags)!.Invoke(page, null)!;
        Check($"the open apps list has {menu.Items.Count} entries", menu.Items.Count > 0);
        SettingsScroll(w).ScrollToEnd(); Wait(150);
        Check("Back stays visible while scrolled", Inside<Button>(page).First().TransformToAncestor(w).Transform(default).Y is >= 0 and < 80);
        Press(Inside<Button>(page).First()); Wait(100);
        Check("Back leaves Settings", !Seen("Page") && Find<Grid>(w, "Main").IsEnabled);
        w.Width = 820; w.Height = 560;
        w.OpenApp("Houdini"); Wait(400);
        Shot(w, "f-smallest");
        w.Close();
        if (failed > 0) throw new Exception(failed + " checks failed");
    }

    sealed class FakeGitHub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken cancel) { Asked.Add(r.RequestUri!.AbsoluteUri); return Task.FromResult(answer(r)); }
    }

    /// <summary>The updater against a made-up GitHub. Nothing goes online and no installed file is touched.</summary>
    static void Updates()
    {
        string temp = Path.Combine(output, "swap"), from = Path.Combine(temp, "from"), to = Path.Combine(temp, "to");
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(from); Directory.CreateDirectory(to);
        string[] names = ["WorkLapse.exe", "WorkLapse.Viewer.exe", "WorkLapse.Viewer.dll", "WorkLapse.Core.dll"];
        foreach (string n in names) { File.WriteAllText(Path.Combine(from, n), "new " + n); File.WriteAllText(Path.Combine(to, n), "old " + n); }
        byte[] Zip(string folder) { var m = new MemoryStream(); System.IO.Compression.ZipFile.CreateFromDirectory(folder, m); return m.ToArray(); }
        byte[] good = Zip(from), served = good;
        string tag = "v99.0.0", digest = "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(good)).ToLowerInvariant();
        HttpStatusCode code = HttpStatusCode.OK;
        const string file = "https://api.github.com/repos/x/y/releases/assets/1";
        var fake = new FakeGitHub(r => code != HttpStatusCode.OK ? new HttpResponseMessage(code) : r.RequestUri!.AbsoluteUri == file
            ? new HttpResponseMessage { Content = new ByteArrayContent(served) }
            : new HttpResponseMessage { Content = new StringContent($$"""{"tag_name":"{{tag}}","body":"Faster scrubbing.\nNew export shapes.","assets":[{"name":"WorkLapse.zip","url":"{{file}}","digest":"{{digest}}"}]}""") });
        Updater.Handler = fake;
        T Get<T>(Task<T> t) { Until(() => t.IsCompleted, 5000); return t.GetAwaiter().GetResult(); }
        string Problem(Func<Task> act) { Task t = act(); Until(() => t.IsCompleted, 5000); return t.Exception?.InnerException is UpdateException e ? e.Message : t.Exception?.InnerException?.GetType().Name ?? ""; }

        Update u = Get(Updater.Check())!;
        Check($"finds a newer version ({Updater.Current} to {u.Version})", u.Version == new Version(99, 0, 0) && u.Notes.StartsWith("Faster"));
        Check("asks only this project's releases", fake.Asked.All(a => a == "https://api.github.com/repos/itmesato/WorkLapse/releases/latest"));
        tag = "v" + Updater.Current;
        Check("the same version is not an update", Get(Updater.Check()) is null);
        tag = "v0.9.0";
        Check("an older version is not an update", Get(Updater.Check()) is null);
        code = HttpStatusCode.NotFound; Check("no release: " + Problem(() => Updater.Check()), Problem(() => Updater.Check()).Contains("wasn't found"));
        code = HttpStatusCode.Forbidden; Check("GitHub's limit is explained", Problem(() => Updater.Check()).Contains("limiting"));
        code = HttpStatusCode.OK; tag = "v99.0.0";

        var progress = new Progress<double>();
        string folder = Get(Updater.Download(u, progress, default));
        Check("downloads and unpacks", names.All(n => File.Exists(Path.Combine(folder, n))));
        served = [.. good]; served[good.Length / 2] ^= 1;
        Check("a damaged download is refused", Problem(() => Updater.Download(u, progress, default)).Contains("damaged"));
        served = good;
        Check("a download from another site is refused", Problem(() => Updater.Download(u with { FileUrl = "https://example.com/WorkLapse.zip" }, progress, default)).Contains("refused"));

        // A file no other program may move, in the middle of the swap
        string locked = Path.Combine(to, "WorkLapse.Viewer.dll");
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
            try { Updater.Swap(from, to); Check("a locked file stops the update", false); }
            catch (UpdateException) { Check("a locked file stops the update", true); }
        Check("and the old version is put back whole", names.All(n => File.ReadAllText(Path.Combine(to, n)) == "old " + n) && Directory.GetFiles(to).Length == names.Length);
        Updater.Swap(from, to);
        Check("a normal swap replaces every file", names.All(n => File.ReadAllText(Path.Combine(to, n)) == "new " + n));

        // In the window
        new Settings { Sounds = false }.Repaired().Save();
        Directory.CreateDirectory(AppPaths.DefaultCaptures);
        MainWindow w = Open();
        Until(() => Find<Button>(w, "UpdateButton").IsVisible, 6000);
        Check("the window offers the update by itself: " + Find<Button>(w, "UpdateButton").Content, Find<Button>(w, "UpdateButton").IsVisible);
        Click(w, "UpdateButton"); Wait(300);
        Shot(w, "u-card");
        w.CloseCard();
        Click(w, "SettingsButton"); Wait(1200);
        SettingsScroll(w).ScrollToEnd(); Wait(200);
        Shot(w, "u-settings");
        tag = "v" + Updater.Current;
        Inside<Button>(Find<Border>(w, "Page")).Single(b => b.Content as string == "Check for updates").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Wait(500);
        Check("checking by hand says it's the newest", Inside<TextBlock>(Find<Border>(w, "Page")).Any(t => t.Text == "You have the newest version.") && !Find<Button>(w, "UpdateButton").IsVisible);
        int asked = fake.Asked.Count;
        w.Close();
        new Settings { Sounds = false, CheckForUpdates = false }.Repaired().Save();
        w = Open(); Wait(3000); w.Close();
        Check("switched off, it doesn't contact GitHub", fake.Asked.Count == asked);
        if (failed > 0) throw new Exception(failed + " checks failed");
    }

    /// <summary>
    /// Really updates the copy of WorkLapse this file sits beside, from GitHub. Only for a throwaway copy built with an
    /// older -p:Version. It starts the new version's window, so run it on another desktop.
    /// </summary>
    static void RealUpdate()
    {
        void Log(string s) => File.AppendAllText(Path.Combine(output, "real-update.txt"), s + "\n");
        try
        {
            if (Path.GetFullPath(AppContext.BaseDirectory).StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "WorkLapse"), StringComparison.OrdinalIgnoreCase)) throw new Exception("this is the installed copy");
            MainWindow w = Open();
            var clock = Stopwatch.StartNew();
            Until(() => Find<Button>(w, "UpdateButton").IsVisible, 20000);
            Log($"{Updater.Current} offers: {Find<Button>(w, "UpdateButton").Content} after {clock.ElapsedMilliseconds} ms");
            Click(w, "UpdateButton"); Wait(200);
            clock.Restart();
            Inside<Button>(Find<Border>(w, "Card")).Single(b => b.Content as string == "Update now").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Until(() => !w.IsVisible, 40000);
            Log(w.IsVisible ? "not updated: " + string.Join(" | ", Inside<TextBlock>(Find<Border>(w, "Card")).Select(t => t.Text)) : $"updated and closed after {clock.ElapsedMilliseconds} ms");
        }
        catch (Exception e) { Log(e.ToString()); throw; }
    }

    /// <summary>The Install FFmpeg button. With real, it downloads the real one from GitHub and makes a video with it.</summary>
    static void Ffmpeg(string source, bool real)
    {
        if (Directory.Exists(Exporter.OwnFfmpeg)) Directory.Delete(Exporter.OwnFfmpeg, true);
        Exporter.OnlyOwn = true; // this PC may have another copy
        string exe = Path.Combine(Exporter.OwnFfmpeg, "ffmpeg.exe");
        Sample(source);
        new Settings { Sounds = false, CheckForUpdates = false }.Repaired().Save();
        FakeGitHub? fake = null;
        var code = HttpStatusCode.OK;
        byte[] served = [];
        if (!real)
        {
            var m = new MemoryStream();
            using (var z = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create, true))
                foreach (string n in new[] { "x/LICENSE", "x/bin/ffmpeg.exe", "x/bin/ffplay.exe" }) { using var s = new StreamWriter(z.CreateEntry(n).Open()); s.Write("made-up " + n); }
            served = m.ToArray();
            FfmpegInstaller.Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(served));
            Updater.Handler = fake = new FakeGitHub(_ => code != HttpStatusCode.OK ? new HttpResponseMessage(code) : new HttpResponseMessage { Content = new ByteArrayContent(served) });
        }
        MainWindow w = Open();
        Until(() => Find<Image>(w, "Preview").Source is not null, 5000);
        UserControl? Card() => Find<Border>(w, "Card").Child as UserControl;
        bool Says(string text) => Card() is { } c && Inside<TextBlock>(c).Any(t => t.Text.Contains(text));
        Button? Named(DependencyObject? where, string text) => where is null ? null : Inside<Button>(where).FirstOrDefault(b => b.Content as string == text);
        void Press(Button? b) => (b ?? throw new Exception("button not found")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        bool Clean() => !File.Exists(Path.Combine(Updater.WorkFolder, "ffmpeg.zip")) && !File.Exists(Path.Combine(Updater.WorkFolder, "ffmpeg.exe"));

        Click(w, "ExportButton"); Wait(300);
        Shot(w, "m-missing");
        Check("without FFmpeg, Export offers to install it", Named(Card(), "Install FFmpeg") is not null);
        Check("nothing is downloaded before the button is pressed", fake is null || fake.Asked.Count == 0);
        if (real)
        {
            var clock = Stopwatch.StartNew();
            Press(Named(Card(), "Install FFmpeg")); Wait(1500);
            Shot(w, "m-downloading");
            Press(Named(Card(), "Cancel"));
            Until(() => Named(Card(), "Install FFmpeg") is not null, 5000);
            Check("Cancel stops the download and leaves nothing", Named(Card(), "Install FFmpeg") is not null && Clean() && !File.Exists(exe));
            clock.Restart();
            Press(Named(Card(), "Install FFmpeg"));
            Until(() => Card() is ExportCard || Named(Card(), "Try again") is not null, 60000);
            Console.WriteLine($"installed in {clock.Elapsed.TotalSeconds:0.0} s, {(File.Exists(exe) ? new FileInfo(exe).Length >> 20 : 0)} MB on disk");
        }
        else
        {
            byte[] good = served;
            served = [.. good]; served[good.Length / 2] ^= 1;
            Press(Named(Card(), "Install FFmpeg")); Until(() => Named(Card(), "Try again") is not null, 5000);
            Shot(w, "m-failed");
            Check("a changed file is refused and nothing is installed", Says("damaged") && Says("ffmpeg.org") && Clean() && !File.Exists(exe));
            served = good; code = HttpStatusCode.NotFound;
            Press(Named(Card(), "Try again")); Until(() => Says("wasn't found on GitHub"), 5000);
            Check("a missing file is explained", Says("wasn't found on GitHub") && !File.Exists(exe));
            code = HttpStatusCode.OK;
            Press(Named(Card(), "Not now")); Wait(100);
            Check("Not now closes it", Card() is null && Find<Grid>(w, "Main").IsEnabled);

            // The same from Settings
            Click(w, "SettingsButton"); Wait(1200);
            Border page = Find<Border>(w, "Page");
            Named(page, "Install FFmpeg")!.BringIntoView(); Wait(200);
            Shot(w, "m-settings");
            Press(Named(page, "Install FFmpeg")); Wait(200);
            Press(Named(Card(), "Install FFmpeg")); Until(() => Says("FFmpeg is installed"), 5000);
            Check("Settings installs it too, and its section goes away", Says("FFmpeg is installed") && !Named(page, "Install FFmpeg")!.IsVisible);
            Check("only FFmpeg and its licence are kept", Directory.GetFiles(Exporter.OwnFfmpeg).Select(Path.GetFileName).Order().SequenceEqual(["ffmpeg.exe", "LICENSE.txt"]) && File.ReadAllText(exe) == "made-up x/bin/ffmpeg.exe" && Clean());
            Press(Named(Card(), "OK")); w.ShowPage(null); Wait(100);
            Click(w, "ExportButton"); Wait(200);
        }
        Check("then Export opens as usual", Card() is ExportCard && Named(Card(), "Export") is not null);
        if (real)
        {
            Press(Named(Card(), "Export"));
            Until(() => Named(Card(), "Close") is not null, 60000);
            Shot(w, "m-exported");
            var video = new DirectoryInfo(AppPaths.Exports).GetFiles("*.mp4").FirstOrDefault();
            Check($"it makes a real video ({video?.Name}, {video?.Length / 1024} KB)", Says("Done") && video is { Length: > 10000 });
        }
        w.Close();
        if (failed > 0) throw new Exception(failed + " checks failed");
    }

    static void Export(string source)
    {
        MainWindow w = Open();
        Wait(1200);
        string ffmpeg = Exporter.FindFfmpeg() ?? throw new Exception("no FFmpeg");
        Console.WriteLine("FFmpeg: " + ffmpeg);
        List<string> images = [.. Directory.GetFiles(source, "*.jpg")];
        // Two sizes in one video: pretend a second monitor of another size.
        string small = Path.Combine(output, "small.jpg");
        var scaled = new TransformedBitmap(new BitmapImage(new Uri(images[0])), new ScaleTransform(0.5, 0.4));
        var enc = new JpegBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(scaled));
        using (FileStream f = File.Create(small)) enc.Save(f);
        var mixed = images.Take(5).Concat(Enumerable.Repeat(small, 5)).Concat(images.Take(5)).ToList();
        var progress = new Progress<(double, string)>();
        void Make(string name, List<string> frames, double? seconds, int width, int height)
        {
            var clock = Stopwatch.StartNew();
            Task<List<string>> t = Task.Run(() => Exporter.Run(ffmpeg, [new ExportJob(name, frames)], seconds, width, height, progress, CancellationToken.None));
            Until(() => t.IsCompleted, 60000);
            Console.WriteLine($"{t.Result[0]} {new FileInfo(t.Result[0]).Length / 1024} KB in {clock.Elapsed.TotalSeconds:0.0} s");
        }
        Make("mixed sizes", mixed, 2, 2560, 1440);
        Make("vertical", images, 2, 1080, 1920);
        Make("wide", images, 1, 5120, 2160);
        var cancel = new CancellationTokenSource();
        Task<List<string>> c = Task.Run(() => Exporter.Run(ffmpeg, [new ExportJob("cancelled", images)], 60, 2560, 1440, progress, cancel.Token));
        Wait(1500);
        cancel.Cancel();
        Until(() => c.IsCompleted, 5000);
        Console.WriteLine($"cancel: {c.Status}, leftovers: {Directory.GetFiles(AppPaths.Exports, "cancelled*").Length}");
        string junk = Path.Combine(output, "worklapse-recycle-test.txt");
        File.WriteAllText(junk, "");
        Console.WriteLine($"recycle: {RecorderClient.Recycle([junk])}, still there: {File.Exists(junk)}");
        w.Close();
    }

    /// <summary>Two days of made-up work, as links to a few real images so they take no space.</summary>
    static void Sample(string source)
    {
        if (Directory.Exists(AppPaths.DefaultCaptures)) return;
        string[] images = Directory.GetFiles(source, "*.jpg");
        int n = 0;
        void Work(string app, DateTime start, double minutes, params char[] monitors)
        {
            for (double s = 0; s < minutes * 60; s += 20)
                for (int m = 0; m < monitors.Length; m++)
                {
                    DateTime t = start.AddSeconds(s).AddMilliseconds(m);
                    string dir = Path.Combine(AppPaths.DefaultCaptures, Naming.DayFolder(t, 4), app);
                    Directory.CreateDirectory(dir);
                    if (!CreateHardLinkW(Path.Combine(dir, Naming.FileName(t, monitors[m])), images[n++ % images.Length], 0)) throw new Exception("link failed");
                }
        }
        DateTime d = DateTime.Today;
        Work("Houdini", d.AddHours(9.2), 70, 'A'); Work("Blender", d.AddHours(10.5), 95, 'A'); Work("After Effects", d.AddHours(12.2), 20, 'A');
        Work("Blender", d.AddHours(13.5), 60, 'A', 'C'); Work("Houdini", d.AddHours(14.6), 80, 'A');
        Work("Houdini", d.AddDays(-1).AddHours(21), 240, 'A'); Work("Krita", d.AddDays(-1).AddHours(11), 45, 'C'); Work("Blender", d.AddDays(-5).AddHours(15), 100, 'A');
    }

    const System.Reflection.BindingFlags BindingFlags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
    static int Count(MainWindow w) => ((List<Capture>)typeof(MainWindow).GetField("all", BindingFlags)!.GetValue(w)!).Count;
    static T Find<T>(MainWindow w, string name) => (T)w.FindName(name)!;
    static void Click(MainWindow w, string name) => Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    static void Raise(Timeline line, string name, params object[] values) => ((Delegate)typeof(Timeline).GetField(name, BindingFlags)!.GetValue(line)!).DynamicInvoke(values);
    static void Wait(int ms) => Until(() => false, ms);

    static void Until(Func<bool> ready, int ms)
    {
        var clock = Stopwatch.StartNew();
        while (!ready() && clock.ElapsedMilliseconds < ms)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(1);
        }
    }

    static void Shot(MainWindow w, string name, double scale = 1)
    {
        foreach (Window x in Application.Current.Windows) if (x.Left > -20000) throw new Exception("a test window is on the screen");
        var content = (FrameworkElement)w.Content;
        var picture = new RenderTargetBitmap((int)(content.ActualWidth * scale), (int)(content.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (DrawingContext dc = back.RenderOpen()) dc.DrawRectangle(w.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        picture.Render(back);
        picture.Render(content);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream f = File.Create(Path.Combine(output, name + ".png"));
        png.Save(f);
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool CreateHardLinkW(string link, string file, nint security);
}
