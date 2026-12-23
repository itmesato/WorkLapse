using WorkLapse.Core;

// A small runner with no packages to download. Each test throws when something is wrong.
// Always a throwaway folder: these tests write settings, and must never reach the real ones.
string testData = Path.Combine(Path.GetTempPath(), "WorkLapse.Tests." + Environment.ProcessId);
Environment.SetEnvironmentVariable("WORKLAPSE_DATA", testData);
if (AppPaths.Data != testData) throw new Exception("The tests are not in their own folder.");

int failed = 0;
void Test(string name, Action body)
{
    try { body(); Console.WriteLine($"ok    {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"FAIL  {name}: {e.Message}"); }
}
static void Same<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
static void True(bool ok, string what = "condition was false") { if (!ok) throw new Exception(what); }
DateTime T(int h, int m = 0, int s = 0, int day = 23) => new(2026, 12, day, h, m, s);
Capture C(DateTime t, string app = "Blender", char mon = 'A') => new(t, app, Naming.DayFolder(t, 4), mon);

var working = new Situation(false, false, false, true, false, TimeSpan.Zero, TimeSpan.FromMinutes(2), false);
Test("records a followed app", () => Same(RecorderState.Recording, RecorderLogic.Decide(working)));
Test("full-screen followed app keeps recording", () => Same(RecorderState.Recording, RecorderLogic.Decide(working with { FrontIsFullScreen = true })));
Test("full-screen game sleeps", () => Same(RecorderState.Asleep, RecorderLogic.Decide(working with { FollowedAppInFront = false, FrontIsFullScreen = true })));
Test("other app waits", () => Same(RecorderState.Waiting, RecorderLogic.Decide(working with { FollowedAppInFront = false })));
Test("no input goes idle", () => Same(RecorderState.Idle, RecorderLogic.Decide(working with { IdleFor = TimeSpan.FromMinutes(3) })));
Test("renders can record while idle", () => Same(RecorderState.Recording, RecorderLogic.Decide(working with { IdleFor = TimeSpan.FromMinutes(3), RecordWhileIdle = true })));
Test("locked sleeps, paused wins, error shows", () =>
{
    Same(RecorderState.Asleep, RecorderLogic.Decide(working with { LockedOrSuspended = true }));
    Same(RecorderState.Paused, RecorderLogic.Decide(working with { LockedOrSuspended = true, Paused = true }));
    Same(RecorderState.Error, RecorderLogic.Decide(working with { HasError = true }));
});
Test("waits a second after Alt+Tab and never beats the interval", () =>
{
    Same(21000L, RecorderLogic.NextDue(0, 20000, 10));
    Same(28000L, RecorderLogic.NextDue(18000, 20000, 10));
});

Test("sounds: once per timelapse", () =>
{
    var t = new Timelapse(); var b = TimeSpan.FromMinutes(15);
    True(t.Snapshot(T(10), b)); True(!t.Snapshot(T(10, 0, 10), b)); True(!t.Snapshot(T(10, 14), b), "short break was treated as a start");
    True(t.Snapshot(T(11), b), "long break should start again");
    True(t.End(T(11, 1), b)); True(!t.End(T(11, 1), b), "ended twice"); True(t.Snapshot(T(11, 2), b));
    True(!t.End(T(14), b), "end sound long after stopping");
});

AppWindow W(nint h, nint mon, double cover, bool cursor = false, bool active = false) => new(h, mon, cover, (long)(cover * 1000), cursor, active);
Test("follow me: cursor on the app's tablet window switches", () =>
{
    var c = new ScreenChoice();
    Same((nint)1, c.Pick(ScreenMode.FollowMe, 1, [W(10, 1, 1, true, true), W(11, 3, 1)])[0]);
    Same((nint)3, c.Pick(ScreenMode.FollowMe, 3, [W(10, 1, 1, false, true), W(11, 3, 1, true)])[0]);
    Same((nint)3, c.Pick(ScreenMode.FollowMe, 2, [W(10, 1, 1, false, true), W(11, 3, 1)])[0]); // cursor over a browser: stay
});
Test("follow me: small pop-ups don't switch", () =>
{
    var c = new ScreenChoice();
    c.Pick(ScreenMode.FollowMe, 1, [W(10, 1, 1, true, true)]);
    Same((nint)1, c.Pick(ScreenMode.FollowMe, 2, [W(12, 2, 0.1, true, true), W(10, 1, 1)])[0]);
});
Test("follow me: app moved away or monitor unplugged", () =>
{
    var c = new ScreenChoice();
    c.Pick(ScreenMode.FollowMe, 3, [W(10, 3, 1, true, true)]);
    Same((nint)1, c.Pick(ScreenMode.FollowMe, 2, [W(10, 1, 1, false, true)])[0]);
});
Test("main window: stays until it closes", () =>
{
    var c = new ScreenChoice();
    Same((nint)1, c.Pick(ScreenMode.MainWindow, 3, [W(11, 3, 0.5, true, true), W(10, 1, 1)])[0]);
    Same((nint)1, c.Pick(ScreenMode.MainWindow, 3, [W(11, 3, 2, true, true), W(10, 1, 1)])[0]);
    Same((nint)3, c.Pick(ScreenMode.MainWindow, 3, [W(11, 3, 0.5, true, true)])[0]);
});
Test("every window: one per monitor, no pop-ups", () =>
    Same("1,3", string.Join(",", new ScreenChoice().Pick(ScreenMode.EveryWindow, 1, [W(10, 1, 1), W(11, 3, 0.6), W(12, 3, 0.5), W(13, 2, 0.1)]))));

Test("app matching: case, patterns, grouped names", () =>
{
    var s = new Settings().Repaired();
    Same("Blender", s.Match("BLENDER.EXE")?.Name); Same("Nuke", s.Match("Nuke15.1.exe")?.Name); Same("Houdini", s.Match("hindie.exe")?.Name);
    Same("Godot", s.Match("Godot_v4.4-stable_win64.exe")?.Name); Same(null, s.Match("chrome.exe")?.Name); Same(null, s.Match("houdini_launcher.exe")?.Name);
    s.Apps[0].Enabled = false; Same(null, s.Match("blender.exe")?.Name);
});
Test("file names round-trip", () =>
{
    var t = new DateTime(2026, 12, 23, 14, 30, 5, 123);
    Same("20261223_143005_123_A.jpg", Naming.FileName(t, 'A'));
    True(Naming.TryParse("20261223_143005_123_B.jpg", out var back, out char m)); Same(t, back); Same('B', m);
    foreach (string bad in new[] { "x.jpg", "20261223_143005_123_A.jpg.tmp", "20261323_143005_123_A.jpg", "20261223_143005_123_a.png" }) True(!Naming.TryParse(bad, out _, out _), bad);
});
Test("day ends at 4 am", () => { Same("2026-12-23", Naming.DayFolder(T(3, 59, 59, 24), 4)); Same("2026-12-24", Naming.DayFolder(T(4, 0, 0, 24), 4)); });
Test("folder names are safe", () => Same("A-B", AppPresets.FolderName("A/B. ")));
Test("sessions: other apps don't split, long breaks do", () =>
{
    var s = Sessions.Group([C(T(10)), C(T(10, 5), "AE"), C(T(10, 14)), C(T(10, 40))], TimeSpan.FromMinutes(15), 4);
    Same(3, s.Count); Same(2, s[0].Count); Same(2, s[2].Number);
});
Test("sessions: crossing midnight stays together", () =>
    Same(1, Sessions.Group([C(T(23, 55)), C(T(0, 5, 0, 24)), C(T(0, 15, 0, 24))], TimeSpan.FromMinutes(15), 4).Count));
Test("sessions: separate tracks found, follow-me switches not", () =>
{
    var both = Sessions.Group([C(T(10)), C(T(10).AddMilliseconds(150), mon: 'C'), C(T(10, 0, 10)), C(T(10, 0, 10).AddMilliseconds(150), mon: 'C')], TimeSpan.FromMinutes(15), 4);
    Same("AC", string.Concat(both[0].Tracks));
    Same(0, Sessions.Group([C(T(10)), C(T(10, 0, 10), mon: 'C')], TimeSpan.FromMinutes(15), 4)[0].Tracks.Count);
});
Test("hours ignore gaps over the idle limit", () =>
    Same(TimeSpan.FromMinutes(2), Sessions.Hours([C(T(10)), C(T(10, 1)), C(T(10, 30)), C(T(10, 31))], TimeSpan.FromMinutes(2))["Blender"]));
Test("nearest capture", () =>
{
    List<Capture> l = [C(T(10)), C(T(11)), C(T(12))];
    Same(0, Library.Nearest(l, T(9))); Same(1, Library.Nearest(l, T(11, 20))); Same(2, Library.Nearest(l, T(11, 40))); Same(2, Library.Nearest(l, T(20))); Same(-1, Library.Nearest([], T(9)));
});
Test("time map: gaps removed and reversible", () =>
{
    var m = TimeMap.WithoutGaps([(T(10), T(11)), (T(10, 30), T(11, 30)), (T(15), T(16))]);
    Same(2, m.Pieces.Count); True(m.ToX(T(12)) == m.Pieces[0].To); True(Math.Abs(m.ToX(T(16)) - 1) < 1e-9);
    foreach (var t in new[] { T(10), T(11, 7), T(15, 20), T(16) }) True((m.ToTime(m.ToX(t)) - t).Duration() < TimeSpan.FromSeconds(1), $"{t}");
    True(TimeMap.WithoutGaps([]).Pieces.Count == 1);
});

unsafe void Unchanged()
{
    const int w = 2560, h = 1440;
    var px = new uint[w * h];
    Array.Fill(px, 0x303030u);
    fixed (uint* p = px)
    {
        byte[] before = FrameCompare.Shrink((byte*)p, w, h, w * 4);
        True(!FrameCompare.Changed(before, FrameCompare.Shrink((byte*)p, w, h, w * 4)), "identical frames differ");
        for (int y = 700; y < 706; y++) for (int x = 1200; x < 1206; x++) p[y * w + x] = 0xC0C0C0; // a 6-pixel dab
        True(FrameCompare.Changed(before, FrameCompare.Shrink((byte*)p, w, h, w * 4)), "small stroke missed");
    }
    True(FrameCompare.Changed(null, new byte[1]));
}
Test("unchanged-frame check sees a tiny stroke", Unchanged);

unsafe void Smaller()
{
    Same((2560, 1440), FrameScale.Fit(2560, 1440, 0)); Same((1920, 1080), FrameScale.Fit(2560, 1440, 1080)); Same((2560, 1080), FrameScale.Fit(2560, 1080, 1440)); Same((1706, 720), FrameScale.Fit(2560, 1080, 720));
    const int w = 64, h = 48, nw = 30, nh = 22;
    var px = new uint[w * h]; Array.Fill(px, 0xFF204060u);
    var sums = new float[w * 3]; var row = new byte[nw * 3];
    fixed (uint* p = px) fixed (byte* r = row)
    {
        for (int y = 0; y < nh; y++)
        {
            FrameScale.Row((byte*)p, w, h, w * 4, nw, nh, y, r, sums);
            for (int x = 0; x < nw; x++) True(row[x * 3] == 0x60 && row[x * 3 + 1] == 0x40 && row[x * 3 + 2] == 0x20, $"flat colour changed at {x},{y}");
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) p[y * w + x] = x < w / 2 ? 0u : 0xFFFFFFu;
        FrameScale.Row((byte*)p, w, h, w * 4, nw, nh, 5, r, sums);
        True(row[0] == 0 && row[^1] == 255, "left and right mixed up");
    }
}
Test("smaller images keep shape and colour", Smaller);

Test("even frame selection", () =>
{
    int[] p = ExportPlan.Pick(2900, 15); Same(450, p.Length); Same(0, p[0]); Same(2899, p[^1]);
    var steps = p.Zip(p.Skip(1), (a, b) => b - a).Distinct().ToList(); True(steps.Max() - steps.Min() <= 1, "uneven");
    Same(450, ExportPlan.Pick(10, 15).Length); Same(77, ExportPlan.Pick(77, null).Length); Same(0, ExportPlan.Pick(0, 15).Length); Same(1, ExportPlan.Pick(1, null).Length);
});
Test("export sizes are even", () => { Same((2558, 1438), ExportPlan.Size(ExportShape.Original, 2559, 1439)); Same((1080, 1920), ExportPlan.Size(ExportShape.Vertical, 2560, 1440)); });

Test("hotkeys", () =>
{
    Same(new Hotkey(3, 'P'), Hotkey.Parse("Ctrl+Alt+P")); Same(new Hotkey(2, 0x74), Hotkey.Parse("ctrl + f5"));
    foreach (string bad in new[] { "", "P", "Shift+P", "Ctrl+", "Ctrl+A+B", "Ctrl+F99" }) Same(null, Hotkey.Parse(bad));
});
Test("settings: round trip, bad values, damaged file", () =>
{
    var s = new Settings { IntervalSeconds = 5, Screen = ScreenMode.EveryWindow }.Repaired();
    s.Apps.Add(new AppEntry { Name = "Mine", Exes = ["mine.exe"] });
    var back = Settings.FromJson(s.ToJson())!.Repaired();
    Same(5d, back.IntervalSeconds); Same(ScreenMode.EveryWindow, back.Screen); Same("Mine", back.Match("mine.exe")?.Name); Same(s.Apps.Count, back.Apps.Count);
    var odd = Settings.FromJson("""{"IntervalSeconds":-4,"JpegQuality":900,"CapturesFolder":"","Hotkey":"x","Apps":null}""")!.Repaired();
    Same(1d, odd.IntervalSeconds); Same(100, odd.JpegQuality); Same(AppPaths.DefaultCaptures, odd.CapturesFolder); True(odd.Apps.Count > 10);
    Directory.CreateDirectory(AppPaths.Data);
    File.WriteAllText(AppPaths.SettingsFile, "{ broken");
    Same(10d, Settings.Load().IntervalSeconds); True(File.Exists(AppPaths.SettingsFile + ".damaged"));
    back.Save(); Same(5d, Settings.Load().IntervalSeconds);
});
Test("library scan reads 50,000 names quickly", () =>
{
    string root = Path.Combine(AppPaths.Data, "scan");
    if (!Directory.Exists(root))
        for (int d = 1; d <= 10; d++)
            foreach (string app in new[] { "Blender", "Houdini" })
            {
                string dir = Path.Combine(root, $"2026-11-{d:00}", app);
                Directory.CreateDirectory(dir);
                for (int i = 0; i < 2500; i++) File.WriteAllBytes(Path.Combine(dir, Naming.FileName(new DateTime(2026, 11, d, app == "Blender" ? 9 : 16, 0, 0).AddSeconds(i * 9), 'A')), []);
            }
    File.WriteAllText(Path.Combine(root, "2026-11-01", "Blender", "notes.txt"), "");
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var all = Library.Scan(root);
    Console.WriteLine($"      {all.Count} captures in {clock.ElapsedMilliseconds} ms");
    Same(50000, all.Count);
    clock.Restart();
    Same(20, Sessions.Group(all, TimeSpan.FromMinutes(15), 4).Count);
    Console.WriteLine($"      grouped in {clock.ElapsedMilliseconds} ms");
    True(File.Exists(all[123].PathIn(root))); True(Library.TryParsePath(root, all[123].PathIn(root), out var c)); Same(all[123], c);
});

// Program icon, from the same drawing as the tray icon.
if (args is ["--icon", var iconFile])
{
    int[] sizes = [16, 20, 24, 32, 48, 64, 128, 256];
    using var w = new BinaryWriter(File.Create(iconFile));
    w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
    int offset = 6 + 16 * sizes.Length;
    foreach (int s in sizes)
    {
        int bytes = 40 + s * s * 4 + (s + 31) / 32 * 4 * s;
        w.Write((byte)s); w.Write((byte)s); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(bytes); w.Write(offset);
        offset += bytes;
    }
    foreach (int s in sizes)
    {
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); w.Write(new byte[24]);
        uint[] px = IconArt.Draw(s, IconLook.Recording);
        for (int y = s - 1; y >= 0; y--) for (int x = 0; x < s; x++) w.Write(px[y * s + x]);
        w.Write(new byte[(s + 31) / 32 * 4 * s]);
    }
}
if (Directory.Exists(testData)) Directory.Delete(testData, true);
Console.WriteLine(failed == 0 ? "All tests passed." : $"{failed} failed.");
return failed;
