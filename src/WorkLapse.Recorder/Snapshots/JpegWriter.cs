using System.Runtime.InteropServices;
using WorkLapse.Core;
using static WorkLapse.Snapshots.Com;

namespace WorkLapse.Snapshots;

enum Chroma : byte { C420 = 1, C422 = 2, C444 = 3 } // WICJpegYCrCbSubsamplingOption

/// <summary>
/// Saves a frame with the JPEG encoder built into Windows (WIC). Calls COM through vtables,
/// so Native AOT needs no marshalling code. Pixels go in strips, so there is no second full-size copy.
/// </summary>
static unsafe class JpegWriter
{
    static readonly Guid FactoryClass = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
    static readonly Guid FactoryInterface = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
    static readonly Guid JpegContainer = new("19e4a5aa-5662-4fc5-a0c0-1758028e1057");
    static readonly Guid Bgr24 = new("6fddc324-4e03-4bfe-b185-3d77768dc90c");
    const int StripRows = 16;

    /// <summary>Writes to a temporary file, then renames, so a crash can't leave a broken image.</summary>
    public static void Save(Frame frame, string path, float quality, Chroma chroma, Action? onStrip = null, int maxHeight = 0)
    {
        string temp = path + ".tmp";
        try
        {
            Encode(frame, temp, quality, chroma, onStrip, maxHeight);
            File.Move(temp, path);
        }
        catch { File.Delete(temp); throw; }
    }

    static void Encode(Frame f, string path, float quality, Chroma chroma, Action? onStrip, int maxHeight)
    {
        nint factory = 0, stream = 0, encoder = 0, frame = 0, options = 0;
        byte* strip = null;
        var (width, height) = FrameScale.Fit(f.Width, f.Height, maxHeight);
        float[]? sums = height == f.Height ? null : new float[f.Width * 3];
        try
        {
            Check(Native.CoCreateInstance(FactoryClass, 0, 1, FactoryInterface, out factory));
            Check(((delegate* unmanaged<nint, nint*, int>)Slot(factory, 14))(factory, &stream)); // CreateStream
            fixed (char* name = path)
                Check(((delegate* unmanaged<nint, char*, uint, int>)Slot(stream, 15))(stream, name, 0x40000000)); // InitializeFromFilename
            fixed (Guid* jpeg = &JpegContainer)
                Check(((delegate* unmanaged<nint, Guid*, Guid*, nint*, int>)Slot(factory, 8))(factory, jpeg, null, &encoder)); // CreateEncoder
            Check(((delegate* unmanaged<nint, nint, int, int>)Slot(encoder, 3))(encoder, stream, 2)); // Initialize, no cache
            Check(((delegate* unmanaged<nint, nint*, nint*, int>)Slot(encoder, 10))(encoder, &frame, &options)); // CreateNewFrame

            SetOption(options, "ImageQuality", 4 /* VT_R4 */, BitConverter.SingleToInt32Bits(quality));
            SetOption(options, "JpegYCrCbSubsampling", 17 /* VT_UI1 */, (byte)chroma);

            Check(((delegate* unmanaged<nint, nint, int>)Slot(frame, 3))(frame, options)); // Initialize
            Check(((delegate* unmanaged<nint, int, int, int>)Slot(frame, 4))(frame, width, height)); // SetSize
            Guid format = Bgr24;
            Check(((delegate* unmanaged<nint, Guid*, int>)Slot(frame, 6))(frame, &format)); // SetPixelFormat
            if (format != Bgr24) throw new NotSupportedException("The JPEG encoder refused 24-bit colour.");

            int stride = width * 3;
            strip = (byte*)NativeMemory.Alloc((nuint)(stride * StripRows));
            for (int y = 0; y < height; y += StripRows)
            {
                int rows = Math.Min(StripRows, height - y);
                for (int r = 0; r < rows; r++)
                {
                    if (sums is not null) { FrameScale.Row(f.Pixels, f.Width, f.Height, f.Stride, width, height, y + r, strip + r * stride, sums); continue; }
                    byte* src = f.Pixels + (long)(y + r) * f.Stride, dst = strip + r * stride;
                    for (int x = 0; x < f.Width; x++, src += 4, dst += 3)
                    {
                        dst[0] = src[0]; dst[1] = src[1]; dst[2] = src[2];
                    }
                }
                Check(((delegate* unmanaged<nint, int, int, int, byte*, int>)Slot(frame, 10))(frame, rows, stride, rows * stride, strip)); // WritePixels
                onStrip?.Invoke();
            }
            Check(((delegate* unmanaged<nint, int>)Slot(frame, 12))(frame)); // Commit
            Check(((delegate* unmanaged<nint, int>)Slot(encoder, 11))(encoder)); // Commit
        }
        finally
        {
            NativeMemory.Free(strip);
            Release(options); Release(frame); Release(encoder); Release(stream); Release(factory);
        }
    }

    static void SetOption(nint bag, string name, ushort type, int value)
    {
        byte* prop = stackalloc byte[40]; // PROPBAG2: name pointer at 16
        byte* variant = stackalloc byte[24];
        new Span<byte>(prop, 40).Clear();
        new Span<byte>(variant, 24).Clear();
        *(ushort*)variant = type;
        *(int*)(variant + 8) = value;
        fixed (char* n = name)
        {
            *(char**)(prop + 16) = n;
            Check(((delegate* unmanaged<nint, int, byte*, byte*, int>)Slot(bag, 4))(bag, 1, prop, variant)); // Write
        }
    }
}
