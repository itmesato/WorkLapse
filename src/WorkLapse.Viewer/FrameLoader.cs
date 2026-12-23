using System.IO;
using System.Windows.Media.Imaging;

namespace WorkLapse.Viewer;

/// <summary>
/// Decodes images in the background. Only the newest wishes count: scrubbing past a frame drops it from the queue.
/// Small versions are cached up to 100 MB; one full-resolution image is made when the playhead rests.
/// </summary>
sealed class FrameLoader : IDisposable
{
    const long CacheLimit = 100L << 20;
    readonly object gate = new();
    readonly Dictionary<string, LinkedListNode<(string Path, BitmapSource Image)>> cache = [];
    readonly LinkedList<(string Path, BitmapSource Image)> recent = [];
    readonly HashSet<string> busy = [];
    readonly Action<string, BitmapSource, bool> loaded;
    List<string> wanted = [];
    string? wantedFull;
    long cached;
    bool closed;

    /// <summary>Called on a worker thread with the path, the image and whether it is full resolution.</summary>
    public FrameLoader(Action<string, BitmapSource, bool> loaded)
    {
        this.loaded = loaded;
        for (int i = 0; i < 3; i++) new Thread(Work) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Decode" }.Start();
    }

    public int PreviewWidth { get; set; } = 1280;

    public BitmapSource? Cached(string path)
    {
        lock (gate)
        {
            if (!cache.TryGetValue(path, out var node)) return null;
            recent.Remove(node);
            recent.AddFirst(node);
            return node.Value.Image;
        }
    }

    public void Want(List<string> paths)
    {
        lock (gate) { wanted = paths; wantedFull = null; Monitor.PulseAll(gate); }
    }

    public void WantFull(string path)
    {
        lock (gate) { wantedFull = path; Monitor.PulseAll(gate); }
    }

    public void Dispose() { lock (gate) { closed = true; Monitor.PulseAll(gate); } }

    void Work()
    {
        while (true)
        {
            string? path = null;
            bool full = false;
            lock (gate)
            {
                while (true)
                {
                    if (closed) return;
                    path = wanted.Find(p => !cache.ContainsKey(p) && !busy.Contains(p));
                    if (path is not null) { busy.Add(path); break; }
                    if (wantedFull is not null) { (path, wantedFull, full) = (wantedFull, null, true); break; }
                    Monitor.Wait(gate);
                }
            }
            BitmapSource? image = Decode(path, full ? 0 : PreviewWidth);
            lock (gate)
            {
                if (!full)
                {
                    busy.Remove(path);
                    if (image is null) wanted = wanted.FindAll(p => p != path); // deleted or damaged: don't retry forever
                    else if (!cache.ContainsKey(path))
                    {
                        cache[path] = recent.AddFirst((path, image));
                        cached += Bytes(image);
                        while (cached > CacheLimit && recent.Count > 1)
                        {
                            var old = recent.Last!.Value;
                            recent.RemoveLast();
                            cache.Remove(old.Path);
                            cached -= Bytes(old.Image);
                        }
                    }
                }
            }
            if (image is not null) loaded(path, image, full);
        }
    }

    static long Bytes(BitmapSource i) => (long)i.PixelWidth * i.PixelHeight * i.Format.BitsPerPixel / 8;

    /// <summary>Width 0 keeps the full size. Returns null when the file is gone or damaged.</summary>
    public static BitmapSource? Decode(string path, int width)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (width > 0) image.DecodePixelWidth = width;
            image.StreamSource = file;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or System.Runtime.InteropServices.COMException) { return null; }
    }
}
