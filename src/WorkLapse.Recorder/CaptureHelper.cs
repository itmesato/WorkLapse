using System.Diagnostics;
using System.Globalization;
using System.Text;
using WorkLapse.Core;
using WorkLapse.Snapshots;

namespace WorkLapse.Recorder;

enum SnapResult { Saved, Unchanged, LeftApp, Failed, CantSave, HelperGone }

/// <summary>One snapshot order, sent to the helper as a line of text.</summary>
sealed record SnapOrder(nint Monitor, char Letter, int Width, int Height, int Left, int Top, uint AppProcess, int Quality, bool SkipUnchanged, bool Gdi, int MaxHeight, string Path)
{
    public string ToLine() => string.Create(CultureInfo.InvariantCulture,
        $"{Monitor}\t{Letter}\t{Width}\t{Height}\t{Left}\t{Top}\t{AppProcess}\t{Quality}\t{(SkipUnchanged ? 1 : 0)}\t{(Gdi ? 1 : 0)}\t{MaxHeight}\t{Path}");

    public static SnapOrder Parse(string line)
    {
        string[] p = line.Split('\t');
        int N(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        return new(nint.Parse(p[0], CultureInfo.InvariantCulture), p[1][0], N(2), N(3), N(4), N(5), uint.Parse(p[6], CultureInfo.InvariantCulture), N(7), N(8) == 1, N(9) == 1, N(10), p[11]);
    }
}

/// <summary>
/// The second process. It holds the graphics device and does the capturing, comparing, encoding and writing,
/// and exists only around Recording. It ends by itself when its input closes, so it can't outlive the tray program.
/// </summary>
static class CaptureHelper
{
    public static int Run()
    {
        Win32.SetPriorityClass(Native.GetCurrentProcess(), 0x4000 /* below normal */);
        Win32.PreferEfficiency();
        Native.CoInitializeEx(0, 0);
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using Stream output = Console.OpenStandardOutput();
        var before = new Dictionary<char, byte[]>();
        GpuCapture? gpu = null;
        while (input.ReadLine() is { } line)
        {
            SnapResult result;
            try { result = Snap(SnapOrder.Parse(line)); }
            catch (Exception)
            {
                // Expected on the lock screen, an admin prompt or a driver restart. Start clean next time.
                result = SnapResult.Failed;
                gpu?.Dispose();
                gpu = null;
            }
            output.WriteByte((byte)('0' + (int)result));
            output.Flush();
        }
        gpu?.Dispose();
        return 0;

        unsafe SnapResult Snap(SnapOrder o)
        {
            var bounds = new Rect { Left = o.Left, Top = o.Top, Right = o.Left + o.Width, Bottom = o.Top + o.Height };
            using Frame frame = o.Gdi
                ? Frame.FromDesktop(bounds)
                : (gpu ??= new GpuCapture()).Capture(new Screen(o.Monitor, o.Letter, "", bounds, false, ""));
            // The app must still be in front, or this could be a frame of something private.
            Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint front);
            if (front != o.AppProcess) return SnapResult.LeftApp;
            byte[] small = FrameCompare.Shrink(frame.Pixels, frame.Width, frame.Height, frame.Stride);
            if (o.SkipUnchanged && !FrameCompare.Changed(before.GetValueOrDefault(o.Letter), small)) return SnapResult.Unchanged;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(o.Path)!);
                JpegWriter.Save(frame, o.Path, o.Quality / 100f, Chroma.C444, maxHeight: o.MaxHeight);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { return SnapResult.CantSave; }
            before[o.Letter] = small;
            return SnapResult.Saved;
        }
    }
}

/// <summary>The tray program's side: starts the helper when needed and posts its answers to the window.</summary>
sealed class HelperLink(nint window, uint resultMessage)
{
    // The graphics-card method gains about 9 KB per snapshot inside Windows, so start afresh now and then.
    const int SnapshotsPerProcess = 500;
    Process? process;
    int sent, generation;
    long busySince;

    public int Pending { get; private set; }
    public bool IsRunning => process is not null;

    public void Send(SnapOrder order)
    {
        if (process is { HasExited: true } || sent >= SnapshotsPerProcess && Pending == 0) Stop();
        if (process is null) Start();
        try
        {
            process!.StandardInput.Write(order.ToLine() + "\n");
            process.StandardInput.Flush();
            sent++;
            if (Pending++ == 0) busySince = Environment.TickCount64;
        }
        catch (IOException) { Stop(); throw; }
    }

    /// <summary>Returns true when the message is current, and marks one order as done.</summary>
    public bool Accept(int fromGeneration, SnapResult result)
    {
        if (fromGeneration != generation) return false;
        if (result == SnapResult.HelperGone) { bool expected = Pending == 0; Stop(); return !expected; }
        Pending--;
        busySince = Environment.TickCount64;
        return true;
    }

    public bool IsStuck => Pending > 0 && Environment.TickCount64 - busySince > 15000;

    public void Stop(bool kill = false)
    {
        generation++;
        Pending = sent = 0;
        if (process is null) return;
        try { process.StandardInput.Close(); } catch (IOException) { }
        if (kill) try { process.Kill(); } catch (InvalidOperationException) { }
        process.Dispose();
        process = null;
    }

    void Start()
    {
        process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--capture-helper")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
        })!;
        int mine = generation;
        Stream answers = process.StandardOutput.BaseStream;
        new Thread(() =>
        {
            try
            {
                for (int b; (b = answers.ReadByte()) >= 0;) Win32.PostMessage(window, resultMessage, (nuint)(b - '0'), mine);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
            Win32.PostMessage(window, resultMessage, (nuint)SnapResult.HelperGone, mine);
        }, 128 * 1024) { IsBackground = true }.Start();
    }
}
