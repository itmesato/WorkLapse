using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

sealed record ExportJob(string Name, List<string> Frames);

/// <summary>Makes videos with FFmpeg as a separate low-priority process. Captures are only read.</summary>
static class Exporter
{
    static readonly Dictionary<(string, int, int), (string Name, string[] Options)> known = [];

    /// <summary>Where the install button puts FFmpeg. Outside the app's folder, so updates leave it alone.</summary>
    public static string OwnFfmpeg => Path.Combine(AppPaths.Data, "FFmpeg");
    internal static bool OnlyOwn; // for tests, as if this PC had no other copy

    /// <summary>Next to the app, the copy WorkLapse installed, on the PATH, or the copy that comes with Krita.</summary>
    public static string? FindFfmpeg()
    {
        if (OnlyOwn) return Path.Combine(OwnFfmpeg, "ffmpeg.exe") is var own && File.Exists(own) ? own : null;
        var places = new List<string> { AppContext.BaseDirectory, AppPaths.Data, OwnFfmpeg };
        places.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        places.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links"));
        places.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Krita (x64)\bin"));
        return places.Select(p => Path.Combine(p, "ffmpeg.exe")).FirstOrDefault(File.Exists);
    }

    /// <summary>The largest image in the selection. Looks at one image per day and monitor.</summary>
    public static (int Width, int Height) LargestSize(IEnumerable<Capture> captures, string root)
    {
        var best = (Width: 0, Height: 0);
        foreach (Capture c in captures.DistinctBy(c => (c.Day, c.Monitor)))
            try
            {
                using FileStream f = File.OpenRead(c.PathIn(root));
                BitmapFrame frame = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                if ((long)frame.PixelWidth * frame.PixelHeight > (long)best.Width * best.Height) best = (frame.PixelWidth, frame.PixelHeight);
            }
            catch (Exception e) when (e is IOException or FileFormatException or NotSupportedException) { }
        return best;
    }

    /// <summary>Returns the finished files. On cancel or failure, the video being written is removed.</summary>
    public static async Task<List<string>> Run(string ffmpeg, List<ExportJob> jobs, double? seconds, int width, int height, IProgress<(double Done, string Text)> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(AppPaths.Exports);
        progress.Report((0, "Choosing an encoder..."));
        var encoder = await ChooseEncoder(ffmpeg, width, height, cancel);
        var picks = jobs.ConvertAll(j => ExportPlan.Pick(j.Frames.Count, seconds));
        long total = picks.Sum(p => (long)p.Length), done = 0;
        var files = new List<string>();
        for (int j = 0; j < jobs.Count; j++)
        {
            string output = FreeName(jobs[j].Name), part = output + ".part";
            string text = jobs.Count == 1 ? "Making the video..." : $"Making video {j + 1} of {jobs.Count}...";
            try
            {
                using Process p = Start(ffmpeg, ExportPlan.Arguments(width, height, encoder, part));
                using var ended = new EndProcess(p); // before the partial file is removed
                using var kill = cancel.Register(() => { try { p.Kill(); } catch (InvalidOperationException) { } });
                Task<string> errors = p.StandardError.ReadToEndAsync(CancellationToken.None);
                byte[] image = [];
                int last = -1;
                try
                {
                    foreach (int i in picks[j])
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (i != last)
                        {
                            try { image = await File.ReadAllBytesAsync(jobs[j].Frames[i], cancel); }
                            catch (IOException) { } // deleted meanwhile: hold the previous frame
                            last = i;
                        }
                        await p.StandardInput.BaseStream.WriteAsync(image, cancel);
                        if (++done % 5 == 0) progress.Report(((double)done / total, text));
                    }
                    p.StandardInput.Close();
                }
                catch (IOException) when (!cancel.IsCancellationRequested) { } // FFmpeg stopped early; its message says why
                await p.WaitForExitAsync(CancellationToken.None);
                cancel.ThrowIfCancellationRequested();
                if (p.ExitCode != 0) throw new InvalidOperationException("FFmpeg could not make the video. " + (await errors).Trim().Split('\n')[0]);
                File.Move(part, output);
                files.Add(output);
            }
            catch (IOException) when (cancel.IsCancellationRequested) { throw new OperationCanceledException(cancel); }
            finally { if (File.Exists(part)) File.Delete(part); }
        }
        return files;
    }

    static async Task<(string Name, string[] Options)> ChooseEncoder(string ffmpeg, int width, int height, CancellationToken cancel)
    {
        if (known.TryGetValue((ffmpeg, width, height), out var found)) return found;
        foreach (var e in ExportPlan.Encoders(width, height))
        {
            using Process p = Start(ffmpeg, ExportPlan.Trial(width, height, e));
            Task<string> errors = p.StandardError.ReadToEndAsync(CancellationToken.None);
            try
            {
                await p.StandardInput.BaseStream.WriteAsync(new byte[width * height * 3 / 2 * 2], cancel); // two blank frames
                p.StandardInput.Close();
            }
            catch (IOException) { } // this encoder refused
            await p.WaitForExitAsync(cancel);
            await errors;
            if (p.ExitCode == 0) return known[(ffmpeg, width, height)] = e;
        }
        throw new InvalidOperationException($"This FFmpeg can't make a {width}x{height} video. Try the 1080p shape.");
    }

    static Process Start(string ffmpeg, List<string> arguments)
    {
        Process p = Process.Start(new ProcessStartInfo(ffmpeg, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true })!;
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // already finished
        return p;
    }

    /// <summary>Makes sure FFmpeg has let go of the file, however the export ends.</summary>
    sealed class EndProcess(Process p) : IDisposable
    {
        public void Dispose()
        {
            try { if (!p.HasExited) p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            p.WaitForExit(5000);
        }
    }

    static string FreeName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '-');
        string path = Path.Combine(AppPaths.Exports, name + ".mp4");
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(AppPaths.Exports, $"{name} ({i}).mp4");
        return path;
    }
}
