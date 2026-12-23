using System.Globalization;

namespace WorkLapse.Core;

public enum ExportShape { Original, Hd1080, Vertical }
public enum ExportSplit { OneVideo, PerApp, PerSession }

public static class ExportPlan
{
    public const int Fps = 30;

    /// <summary>Picks frames evenly for a fixed length. With too few frames, some are held longer.</summary>
    public static int[] Pick(int available, double? seconds)
    {
        int wanted = seconds is { } s ? Math.Max(1, (int)Math.Round(s * Fps)) : available;
        if (available == 0) return [];
        var picked = new int[wanted];
        for (int i = 0; i < wanted; i++)
            picked[i] = wanted == 1 ? 0 : (int)((long)i * (available - 1) / (wanted - 1));
        return picked;
    }

    /// <summary>Even dimensions, as H.264 needs.</summary>
    public static (int Width, int Height) Size(ExportShape shape, int width, int height) => shape switch
    {
        ExportShape.Hd1080 => (1920, 1080),
        ExportShape.Vertical => (1080, 1920),
        _ => (Math.Max(2, width & ~1), Math.Max(2, height & ~1)),
    };

    /// <summary>Encoders to try, best first. H.264 on graphics cards stops at 4096 pixels wide.</summary>
    public static (string Name, string[] Options)[] Encoders(int width, int height) => Math.Max(width, height) > 4096
        ? [("hevc_nvenc", ["-preset", "p5", "-cq", "21", "-b:v", "0", "-tag:v", "hvc1"]),
           ("libx265", ["-crf", "20", "-tag:v", "hvc1"]),
           ("hevc_qsv", ["-global_quality", "21", "-tag:v", "hvc1"]),
           ("hevc_mf", ["-b:v", Rate(width, height), "-tag:v", "hvc1"])]
        : [("h264_nvenc", ["-preset", "p5", "-cq", "19", "-b:v", "0"]),
           ("libx264", ["-crf", "18", "-preset", "medium"]),
           ("h264_qsv", ["-global_quality", "19"]),
           ("h264_mf", ["-b:v", Rate(width, height)]),
           ("libopenh264", ["-b:v", Rate(width, height)])];

    static string Rate(int width, int height) => ((long)(width * (long)height * Fps * 0.2)).ToString(CultureInfo.InvariantCulture);

    /// <summary>Fits and pads, never stretches. JPEG's full-range colours become standard video colours.</summary>
    public static string Filter(int width, int height) =>
        $"scale={width}:{height}:force_original_aspect_ratio=decrease:force_divisible_by=2:flags=lanczos:in_range=full:out_range=tv:in_color_matrix=bt601:out_color_matrix=bt709," +
        $"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=0x111214,setsar=1,format=yuv420p";

    public static List<string> Arguments(int width, int height, (string Name, string[] Options) encoder, string output) =>
    [
        "-hide_banner", "-loglevel", "error", "-y",
        "-f", "image2pipe", "-c:v", "mjpeg", "-framerate", Fps.ToString(CultureInfo.InvariantCulture), "-i", "pipe:0",
        "-vf", Filter(width, height), "-c:v", encoder.Name, .. encoder.Options,
        "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-color_range", "tv",
        "-movflags", "+faststart", "-f", "mp4", output,
    ];

    /// <summary>A trial at the real size with raw frames from the input, so unsupported encoders and sizes are found before starting.</summary>
    public static List<string> Trial(int width, int height, (string Name, string[] Options) encoder) =>
    [
        "-hide_banner", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "yuv420p", "-s", $"{width}x{height}", "-r", Fps.ToString(CultureInfo.InvariantCulture), "-i", "pipe:0",
        "-c:v", encoder.Name, .. encoder.Options, "-f", "null", "-",
    ];
}

/// <summary>12-hour time and short durations for the screen.</summary>
public static class Words
{
    static readonly CultureInfo C = CultureInfo.InvariantCulture;
    public static string Time(DateTime t) => t.ToString("h:mm tt", C).ToLowerInvariant();
    public static string Hour(DateTime t) => t.ToString(t.Minute == 0 ? "h tt" : "h:mm tt", C).ToLowerInvariant();
    public static string Date(DateTime t) => t.ToString("ddd d MMM", C);
    public static string Duration(TimeSpan t) => t.TotalMinutes < 1 ? "< 1m" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes}m" : $"{(int)t.TotalHours}h {t.Minutes:00}m";
    public static string Size(long bytes) => bytes < 1L << 30 ? $"{bytes / 1048576.0:0} MB" : $"{(bytes / 1073741824.0).ToString("0.0", C)} GB";
}
