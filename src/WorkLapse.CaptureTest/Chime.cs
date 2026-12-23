namespace WorkLapse.CaptureTest;

/// <summary>Soft two-note sounds made in code: rising when a timelapse starts, falling when it ends.</summary>
static unsafe class Chime
{
    public static void Start() => Play(523.25, 783.99); // C5, G5
    public static void End() => Play(783.99, 523.25);

    static void Play(double first, double second)
    {
        const int Rate = 22050, NoteGap = Rate * 13 / 100, Samples = Rate / 2;
        byte[] wav = new byte[44 + Samples * 2];
        using var w = new BinaryWriter(new MemoryStream(wav));
        w.Write("RIFF"u8); w.Write(36 + Samples * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(Samples * 2);
        for (int i = 0; i < Samples; i++)
            w.Write((short)(32767 * 0.16 * (Note(first, i) + Note(second, i - NoteGap))));
        fixed (byte* p = wav) Snapshots.Native.PlaySound(p, 0, 0x0004 | 0x0002); // from memory, no default beep, waits until done

        static double Note(double hz, int i)
        {
            if (i < 0) return 0;
            double t = (double)i / Rate;
            return Math.Sin(2 * Math.PI * hz * t) * Math.Min(1, t / 0.008) * Math.Exp(-t * 11);
        }
    }
}
