using System.Diagnostics;
using System.Globalization;
using WorkLapse.CaptureTest;
using WorkLapse.Snapshots;

// Milestone 1: captures the monitor under the cursor at full resolution and logs timing and memory.
const string Help = """
    WorkLapse capture test

      --method gdi       gdi (plain desktop copy) or wgc (graphics card, no waiting)
      --interval 2       seconds between snapshots
      --seconds 60       stop by itself (default: until Ctrl+C)
      --quality 92       JPEG quality, 1 to 100
      --chroma 444       444, 422 or 420; "all" saves the same frame three ways
      --every-monitor    capture all monitors at each snapshot, not just the one under the cursor
      --smoothness       also measure whether the desktop misses screen refreshes during snapshots
      --out <folder>     default: test-captures next to this program
      --silent           no start and end sounds
    """;

double interval = 2, seconds = 0;
float quality = 92;
Chroma[] chromas = [Chroma.C444];
bool useGpu = false, everyMonitor = false, smoothness = false, silent = false;
string root = Path.Combine(AppContext.BaseDirectory, "test-captures");
try
{
    for (int i = 0; i < args.Length; i++)
        switch (args[i])
        {
            case "--interval": interval = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
            case "--seconds": seconds = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
            case "--quality": quality = float.Parse(args[++i], CultureInfo.InvariantCulture); break;
            case "--chroma":
                chromas = args[++i] switch
                {
                    "444" => [Chroma.C444],
                    "422" => [Chroma.C422],
                    "420" => [Chroma.C420],
                    "all" => [Chroma.C444, Chroma.C422, Chroma.C420],
                    _ => throw new FormatException()
                };
                break;
            case "--method":
                useGpu = args[++i] switch { "gdi" => false, "wgc" => true, _ => throw new FormatException() };
                break;
            case "--every-monitor":everyMonitor = true; break;
            case "--smoothness": smoothness = true; break;
            case "--silent": silent = true; break;
            case "--out": root = Path.GetFullPath(args[++i]); break;
            default: Console.WriteLine(Help); return 1;
        }
    if (!(interval >= 0.1 && interval <= 3600) || !(quality >= 1 && quality <= 100)) throw new FormatException();
}
catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { Console.WriteLine(Help); return 1; }

if (new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < 10L << 30)
{
    Console.WriteLine("Less than 10 GB free on that drive. Not starting.");
    return 1;
}

string folder = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
try { Directory.CreateDirectory(folder); }
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{
    Console.WriteLine($"Can't create {folder}\nIf it is in Documents, Pictures or Desktop, Windows' Controlled Folder Access may be blocking it.");
    return 1;
}
using var log = new StreamWriter(Path.Combine(folder, "log.csv")) { AutoFlush = true };
using var summary = new StreamWriter(Path.Combine(folder, "summary.txt")) { AutoFlush = true };
log.WriteLine("time,front_app,monitor,width,height,capture_ms,save_ms,chroma,file_kb,black_pct,mem_before_mb,mem_peak_mb,working_set_peak_mb");

foreach (string line in Screens.Describe()) Say(line);
Say($"Memory at start: {Mb(Memory().PrivateWorkingSet):0.0} MB");
if (!silent) { Chime.Start(); Say($"Memory after start sound: {Mb(Memory().PrivateWorkingSet):0.0} MB"); }
using GpuCapture? gpu = useGpu ? new GpuCapture() : null;
Say($"Method: {(useGpu ? "wgc (graphics card)" : "gdi")}. Memory before first snapshot: {Mb(Memory().PrivateWorkingSet):0.0} MB");
Say($"Saving to {folder}");
Say("Recording. Press Ctrl+C to stop.\n");
Console.WriteLine("time      app               mon  size        capture   save      file      black  memory before > peak");

using var stop = new ManualResetEventSlim();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };

var rows = new List<(double Capture, double Save, double Peak, double Working)>();
var windows = new List<(long From, long To)>(); // when each snapshot was being taken and saved
var refreshes = new List<long>();
Snapshot? job = null;
Flag finished = new(), failed = new();
string failure = "";
using var jobReady = new AutoResetEvent(false);
using var workerIdle = new ManualResetEventSlim(true);

// One worker does everything after the capture: below-normal priority, efficiency cores preferred.
var worker = new Thread(Work) { Priority = ThreadPriority.BelowNormal, IsBackground = true };
worker.Start();
var watcher = new Thread(WatchRefreshes) { Priority = ThreadPriority.Highest, IsBackground = true };
if (smoothness) watcher.Start();

int skipped = 0;
var clock = Stopwatch.StartNew();
TimeSpan cpuAtStart = Environment.CpuUsage.TotalTime;
double due = 0;
while (!stop.IsSet && !failed.Value && (seconds <= 0 || clock.Elapsed.TotalSeconds < seconds))
{
    if (!workerIdle.IsSet) skipped++; // never build a backlog
    else
    {
        nint current = Screens.UnderCursor();
        foreach (Screen s in Screens.All())
        {
            if (!everyMonitor && s.Handle != current) continue;
            workerIdle.Wait();
            if (failed.Value) break;
            double before = Mb(Memory().PrivateWorkingSet);
            long t0 = Stopwatch.GetTimestamp();
            Frame frame;
            // Expected on the lock screen or an admin prompt. The next snapshot tries again.
            try { frame = gpu is null ? Frame.FromDesktop(s.Bounds) : gpu.Capture(s); }
            catch (Exception e) { Say($"Capture failed on {s.Letter}: {e.Message}"); continue; }
            job = new Snapshot(frame, s, DateTime.Now, FrontApp(), t0, Stopwatch.GetElapsedTime(t0).TotalMilliseconds, before);
            workerIdle.Reset();
            jobReady.Set();
        }
    }
    due += interval;
    while (due < clock.Elapsed.TotalSeconds) { due += interval; skipped++; }
    double wake = seconds > 0 ? Math.Min(due, seconds) : due;
    stop.Wait(TimeSpan.FromSeconds(Math.Max(0, wake - clock.Elapsed.TotalSeconds)));
}

workerIdle.Wait();
double cpu = (Environment.CpuUsage.TotalTime - cpuAtStart).TotalSeconds / clock.Elapsed.TotalSeconds;
finished.Value = true;
jobReady.Set();
worker.Join();
if (smoothness) watcher.Join();
Thread.Sleep(500);

Console.WriteLine();
if (failed.Value) Say($"Stopped: {failure}");
if (rows.Count > 0)
{
    Say($"Images saved: {rows.Count}, snapshots skipped: {skipped}");
    Say($"Capture ms: {Stats(rows.ConvertAll(r => r.Capture))}");
    Say($"Save ms:    {Stats(rows.ConvertAll(r => r.Save))}");
    Say($"Peak memory: {rows.Max(r => r.Peak):0.0} MB private, {rows.Max(r => r.Working):0.0} MB total working set");
}
MemoryCounters end = Memory();
Say($"Memory at end: {Mb(end.PrivateWorkingSet):0.0} MB private, {Mb(end.WorkingSet):0.0} MB total working set");
Say($"CPU: {cpu * 100:0.00}% of one core, {cpu * 100 / Environment.ProcessorCount:0.000}% of the whole processor");
if (smoothness) ReportSmoothness();
if (!silent) Chime.End();
return failed.Value ? 1 : 0;

unsafe void Work()
{
    uint* eco = stackalloc uint[3] { 1, 1, 1 }; // version, control mask, state: execution speed
    Native.SetThreadInformation(Native.GetCurrentThread(), 3 /* ThreadPowerThrottling */, eco, 12);
    Native.CoInitializeEx(0, 0);
    while (true)
    {
        jobReady.WaitOne();
        if (finished.Value) break;
        Snapshot j = job!;
        job = null;
        using (j.Frame)
        {
            try
            {
                double black = j.Frame.BlackPercent();
                foreach (Chroma chroma in chromas) SaveOne(j, chroma, black);
            }
            catch (Exception e) { failure = e.Message; failed.Value = true; }
        }
        windows.Add((j.Started, Stopwatch.GetTimestamp()));
        workerIdle.Set();
    }
    Native.CoUninitialize();
}

void SaveOne(Snapshot j, Chroma chroma, double black)
{
    MemoryCounters m = Memory();
    nuint peak = m.PrivateWorkingSet, working = m.WorkingSet;
    int strips = 0;
    string suffix = chromas.Length > 1 ? "_" + chroma : "";
    string path = Path.Combine(folder, $"{j.Time:yyyyMMdd_HHmmss_fff}_{j.Screen.Letter}{suffix}.jpg");
    long t0 = Stopwatch.GetTimestamp();
    JpegWriter.Save(j.Frame, path, quality / 100, chroma, () =>
    {
        if (strips++ % 16 != 0) return;
        MemoryCounters now = Memory();
        peak = Math.Max(peak, now.PrivateWorkingSet);
        working = Math.Max(working, now.WorkingSet);
    });
    double save = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
    long kb = new FileInfo(path).Length / 1024;
    rows.Add((j.CaptureMs, save, Mb(peak), Mb(working)));
    log.WriteLine($"{j.Time:HH:mm:ss.fff},{j.App},{j.Screen.Letter},{j.Frame.Width},{j.Frame.Height},{j.CaptureMs:0.00},{save:0.0},{chroma},{kb},{black:0.0},{j.MemoryBefore:0.0},{Mb(peak):0.0},{Mb(working):0.0}");
    Console.WriteLine($"{j.Time:HH:mm:ss}  {j.App,-16}  {j.Screen.Letter}    {j.Frame.Width}x{j.Frame.Height,-5}  {j.CaptureMs,5:0.0} ms  {save,4:0} ms  {kb,5} KB  {black,4:0}%  {j.MemoryBefore:0.0} > {Mb(peak):0.0} MB");
}

// Waits for every screen refresh and notes when it came. A long gap means the desktop missed one.
void WatchRefreshes()
{
    while (!finished.Value && Native.DwmFlush() >= 0) refreshes.Add(Stopwatch.GetTimestamp());
}

void ReportSmoothness()
{
    var during = new List<double>();
    var between = new List<double>();
    for (int i = 1, w = 0; i < refreshes.Count; i++)
    {
        long a = refreshes[i - 1], b = refreshes[i];
        while (w < windows.Count && windows[w].To < a) w++;
        (w < windows.Count && windows[w].From < b ? during : between).Add((b - a) * 1000.0 / Stopwatch.Frequency);
    }
    if (during.Count == 0 || between.Count == 0) { Say("Smoothness: not enough data."); return; }
    double limit = between.Order().ElementAt(between.Count / 2) * 1.5;
    Say($"Screen refresh gap ms, normally:         {Stats(between)}, late {between.Count(x => x > limit)} of {between.Count}");
    Say($"Screen refresh gap ms, during snapshots: {Stats(during)}, late {during.Count(x => x > limit)} of {during.Count}");
}

static string Stats(List<double> v)
{
    v = [.. v.Order()];
    return $"median {v[v.Count / 2]:0.0}, 95% {v[(int)((v.Count - 1) * 0.95)]:0.0}, worst {v[^1]:0.0}";
}

static unsafe MemoryCounters Memory()
{
    var m = new MemoryCounters { Size = sizeof(MemoryCounters) };
    Native.GetProcessMemoryInfo(Native.GetCurrentProcess(), ref m, m.Size);
    return m;
}

static double Mb(nuint bytes) => bytes / 1048576.0;

static unsafe string FrontApp()
{
    Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
    nint process = Native.OpenProcess(0x1000 /* query limited information */, 0, pid);
    if (process == 0) return "unknown";
    char* name = stackalloc char[1024];
    uint length = 1024;
    int ok = Native.QueryFullProcessImageName(process, 0, name, ref length);
    Native.CloseHandle(process);
    return ok != 0 ? Path.GetFileNameWithoutExtension(new string(name, 0, (int)length)) : "unknown";
}

void Say(string text)
{
    Console.WriteLine(text);
    lock (summary) summary.WriteLine(text);
}

sealed record Snapshot(Frame Frame, Screen Screen, DateTime Time, string App, long Started, double CaptureMs, double MemoryBefore);

/// <summary>A yes/no shared between threads.</summary>
sealed class Flag { volatile bool value; public bool Value { get => value; set => this.value = value; } }
