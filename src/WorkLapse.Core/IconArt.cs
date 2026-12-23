namespace WorkLapse.Core;

public enum IconLook { Idle, Recording, Snapshot, Error }

/// <summary>Draws the tray and program icons in code, on a 16-unit grid at any size. Pixels are BGRA.</summary>
public static class IconArt
{
    const uint Grey = 0x9A9BA1, Accent = 0xFF7A45, Light = 0xE8E8EA, Amber = 0xF2B33D, Dark = 0x111214;

    public static uint[] Draw(int size, IconLook look)
    {
        const int Sub = 5;
        var pixels = new uint[size * size];
        for (int py = 0; py < size; py++)
            for (int px = 0; px < size; px++)
            {
                double a = 0, r = 0, g = 0, b = 0;
                for (int sy = 0; sy < Sub; sy++)
                    for (int sx = 0; sx < Sub; sx++)
                    {
                        uint? c = Colour(look, (px + (sx + 0.5) / Sub) * 16 / size, (py + (sy + 0.5) / Sub) * 16 / size);
                        if (c is not { } rgb) continue;
                        a++; r += rgb >> 16 & 255; g += rgb >> 8 & 255; b += rgb & 255;
                    }
                if (a > 0) pixels[py * size + px] = (uint)(a * 255 / (Sub * Sub)) << 24 | (uint)(r / a) << 16 | (uint)(g / a) << 8 | (uint)(b / a);
            }
        return pixels;
    }

    static uint? Colour(IconLook look, double x, double y)
    {
        double d = Math.Sqrt((x - 8) * (x - 8) + (y - 8) * (y - 8));
        switch (look)
        {
            case IconLook.Idle: return d is <= 6.8 and >= 5.2 ? Grey : null;
            case IconLook.Recording: return d <= 3.9 ? Accent : d is <= 6.8 and >= 5.2 ? Grey : null;
            case IconLook.Error:
                double half = (y - 1.5) * 0.58;
                if (y is < 1.5 or > 14 || Math.Abs(x - 8) > half) return null;
                return Math.Abs(x - 8) < 0.9 && y is (> 5.5 and < 10) or (> 11 and < 12.7) && Math.Abs(x - 8) < 0.9 ? Dark : Amber;
            default:
                if (Math.Abs(x - 13) + Math.Abs(y - 3) < 2.6) return Accent; // the flash
                if (Math.Abs(x - 13) + Math.Abs(y - 3) < 3.6) return null;
                double lens = Math.Sqrt((x - 7.5) * (x - 7.5) + (y - 9.3) * (y - 9.3));
                bool body = x is > 0.8 and < 14.2 && y is > 5 and < 14 || x is > 4.8 and < 10.2 && y is > 3.2 and <= 5;
                if (!body) return null;
                return lens < 1.7 ? Light : lens < 3 ? Dark : Light;
        }
    }
}
