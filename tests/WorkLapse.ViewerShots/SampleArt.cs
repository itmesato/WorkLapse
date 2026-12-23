using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

/// <summary>
/// Draws made-up creative work in progress, for the pictures in the README. Nobody's real screen is shown there.
/// Each picture takes p from 0 (just started) to 1 (finished).
/// </summary>
static class SampleArt
{
    public const int Width = 1600, Height = 900;
    static readonly Typeface Face = new("Segoe UI"), Bold = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>Saves frames 000.jpg, 001.jpg, ... for one app.</summary>
    public static void Make(string app, string folder, int frames)
    {
        Directory.CreateDirectory(folder);
        Painting? painting = app == "Krita" ? new Painting() : null;
        for (int i = 0; i < frames; i++)
        {
            double p = i / (frames - 1.0);
            BitmapSource? canvas = painting?.At(p);
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
                switch (app)
                {
                    case "Blender": Modelling(dc, p); break;
                    case "Houdini": Nodes(dc, p); break;
                    case "Krita": PaintingApp(dc, p, canvas!); break;
                    default: Motion(dc, p); break;
                }
            var picture = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            var jpg = new JpegBitmapEncoder { QualityLevel = 90 };
            jpg.Frames.Add(BitmapFrame.Create(picture));
            using FileStream f = File.Create(Path.Combine(folder, $"{i:000}.jpg"));
            jpg.Save(f);
        }
    }

    // --- small helpers ---

    static Color Rgb(uint c, double alpha = 1) => Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
    static SolidColorBrush Fill(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static SolidColorBrush Fill(uint c, double alpha = 1) => Fill(Rgb(c, alpha));
    static Pen Line(Color c, double width = 1) { var p = new Pen(Fill(c), width); p.Freeze(); return p; }
    static double Step(double from, double to, double x) { x = Math.Clamp((x - from) / (to - from), 0, 1); return x * x * (3 - 2 * x); }
    static double Mix(double a, double b, double t) => a + (b - a) * t;
    static Color Mix(Color a, Color b, double t) { t = Math.Clamp(t, 0, 1); return Color.FromArgb((byte)Mix(a.A, b.A, t), (byte)Mix(a.R, b.R, t), (byte)Mix(a.G, b.G, t), (byte)Mix(a.B, b.B, t)); }
    static Color Lit(Color c, double light, Color tint) => Color.FromArgb(c.A, (byte)Math.Clamp(c.R * light * tint.R / 255, 0, 255), (byte)Math.Clamp(c.G * light * tint.G / 255, 0, 255), (byte)Math.Clamp(c.B * light * tint.B / 255, 0, 255));
    static void Write(DrawingContext dc, string text, double x, double y, double size = 13, uint colour = 0xB9BAC0, bool bold = false) =>
        dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, bold ? Bold : Face, size, Fill(colour), 1), new Point(x, y));
    static void Box(DrawingContext dc, double x, double y, double w, double h, uint colour, double round = 0, double alpha = 1) => dc.DrawRoundedRectangle(Fill(colour, alpha), null, new Rect(x, y, Math.Max(0, w), Math.Max(0, h)), round, round);
    static void Poly(DrawingContext dc, Brush? fill, Pen? pen, params Point[] points)
    {
        var g = new StreamGeometry();
        using (StreamGeometryContext c = g.Open()) { c.BeginFigure(points[0], true, true); c.PolyLineTo(points[1..], true, false); }
        g.Freeze();
        dc.DrawGeometry(fill, pen, g);
    }

    static double Hash(int x, int y) { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFFFF) / (double)0xFFFFFF; }
    static double Noise(double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double fx = x - ix, fy = y - iy, u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
        return Mix(Mix(Hash(ix, iy), Hash(ix + 1, iy), u), Mix(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), u), v);
    }
    static double Rough(double x, double y, int octaves = 4) { double sum = 0, size = 0.5; for (int i = 0; i < octaves; i++) { sum += size * Noise(x, y); x = x * 2.03 + 17; y = y * 2.03 + 9; size /= 2; } return sum; }

    // --- the island ---

    const double HouseX = -0.56, HouseZ = 0.10;

    static double Ground(double x, double z)
    {
        double r = Math.Sqrt(x * x + z * z) + (Rough(x * 2 + 40, z * 2 + 7, 3) - 0.45) * 0.35;
        double shore = 1 - Step(0.45, 0.98, r), peak = Math.Exp(-((x + 0.18) * (x + 0.18) + (z + 0.15) * (z + 0.15)) * 9);
        return shore * (0.10 + 0.30 * Rough(x * 3 + 5, z * 3 + 11) + 0.62 * peak * (0.7 + 0.6 * Rough(x * 5, z * 5))) - 0.06;
    }

    /// <summary>Cuts a triangle at sea level, so the shore is a smooth line.</summary>
    static List<(double X, double Y, double Z)> AboveWater((double X, double Y, double Z)[] t)
    {
        var kept = new List<(double X, double Y, double Z)>();
        for (int i = 0; i < t.Length; i++)
        {
            var (a, b) = (t[i], t[(i + 1) % t.Length]);
            if (a.Y >= 0) kept.Add(a);
            if (a.Y >= 0 != b.Y >= 0) { double k = a.Y / (a.Y - b.Y); kept.Add((Mix(a.X, b.X, k), 0, Mix(a.Z, b.Z, k))); }
        }
        return kept;
    }

    sealed record View(double Turn, double Tilt, double Zoom, Point Centre)
    {
        public (Point P, double Depth) Project(double x, double y, double z)
        {
            double c = Math.Cos(Turn), s = Math.Sin(Turn), a = x * c - z * s, b = x * s + z * c, ct = Math.Cos(Tilt), st = Math.Sin(Tilt);
            double depth = 3.4 + b * ct - y * st, up = y * ct + b * st, k = Zoom / depth;
            return (new Point(Centre.X + a * k, Centre.Y - up * k), depth);
        }
    }

    sealed record Island(double Height, double Colour, double Trees, double House, double Sunset, double Wire, bool Terrain = false);

    static void DrawIsland(DrawingContext dc, View v, Island s)
    {
        const int n = 44;
        Color tint = Mix(Rgb(0xFFFFFF), Rgb(0xFFC48E), s.Sunset), clay = Rgb(0x9A9CA3);
        var light = new System.Windows.Media.Media3D.Vector3D(Mix(-0.5, -0.8, s.Sunset), Mix(0.85, 0.5, s.Sunset), Mix(-0.35, -0.2, s.Sunset));
        light.Normalize();
        var parts = new List<(double Depth, Action Draw)>();
        double At(int i) => -1.05 + 2.1 * i / n;
        double H(double x, double z) => Ground(x, z) * s.Height;

        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                double x0 = At(i), x1 = At(i + 1), z0 = At(j), z1 = At(j + 1);
                (double X, double Z)[] c = [(x0, z0), (x1, z0), (x1, z1), (x0, z1)];
                foreach (int[] t in new[] { new[] { 0, 1, 2 }, [0, 2, 3] })
                {
                    var w = AboveWater([.. t.Select(k => (c[k].X, Ground(c[k].X, c[k].Z), c[k].Z))]).Select(k => (k.X, Y: k.Y * s.Height, k.Z)).ToArray();
                    if (w.Length < 3) continue;
                    double full = t.Average(k => Math.Max(0, Ground(c[k].X, c[k].Z)));
                    var a = new System.Windows.Media.Media3D.Vector3D(w[1].X - w[0].X, w[1].Y - w[0].Y, w[1].Z - w[0].Z);
                    var b = new System.Windows.Media.Media3D.Vector3D(w[2].X - w[0].X, w[2].Y - w[0].Y, w[2].Z - w[0].Z);
                    var normal = System.Windows.Media.Media3D.Vector3D.CrossProduct(b, a);
                    normal.Normalize();
                    double bright = 0.42 + 0.75 * Math.Max(0, System.Windows.Media.Media3D.Vector3D.DotProduct(normal, light));
                    double grain = Hash(i * 7 + t[1], j * 13) * 0.05;
                    Color land = s.Terrain ? Mix(Mix(Rgb(0x2C3E73), Rgb(0xB0487C), full * 2.6), Rgb(0xFFD27A), full * 2.2 - 0.75)
                        : full < 0.03 ? Rgb(0xE9D3A0) : full < 0.24 ? Mix(Rgb(0x7FB069), Rgb(0x4F8A55), full * 4 + grain * 4) : full < 0.54 ? Mix(Rgb(0x7A7468), Rgb(0x958E82), grain * 14) : Rgb(0xF1F4F7);
                    // Colour spreads outwards from the middle, the way it is painted on
                    double painted = Step(0, 0.25, s.Colour * 1.5 - Math.Sqrt(w[0].X * w[0].X + w[0].Z * w[0].Z));
                    Brush fill = Fill(Lit(Mix(clay, land, painted), bright + grain, tint));
                    Pen? edge = s.Wire > 0.02 ? Line(Rgb(s.Terrain ? 0xFFFFFFu : 0x1B1C20u, s.Wire * (s.Terrain ? 0.22 : 0.55)), 0.8) : Line(((SolidColorBrush)fill).Color, 0.6);
                    var q = w.Select(k => v.Project(k.X, k.Y, k.Z)).ToArray();
                    Point[] points = [.. q.Select(k => k.P)];
                    parts.Add((q.Average(k => k.Depth), () => Poly(dc, fill, edge, points)));
                }
            }

        int wanted = (int)(s.Trees * 150), grown = 0;
        for (int i = 0; grown < wanted && i < 1500; i++)
        {
            double x = Hash(i, 31) * 1.8 - 0.9, z = Hash(i, 77) * 1.8 - 0.9, g = Ground(x, z);
            if (g is < 0.05 or > 0.22 || Math.Abs(x - HouseX) < 0.15 && Math.Abs(z - HouseZ) < 0.15 || x < HouseX && Math.Abs(z - HouseZ) < 0.16) continue;
            grown++;
            double size = (0.05 + 0.035 * Hash(i, 5)) * Step(0, 6, s.Trees * 150 - grown + 1), y = H(x, z);
            Color leaf = Mix(Rgb(0x2F6B4A), Rgb(0x6A9A4B), Hash(i, 9));
            parts.Add((v.Project(x, y, z).Depth - 0.03, () =>
            {
                for (int k = 0; k < 2; k++)
                {
                    var (foot, _) = v.Project(x, y + size * (0.35 + k * 0.6), z);
                    var (top, _) = v.Project(x, y + size * (1.5 + k * 0.6), z);
                    double r = (foot.Y - top.Y) * (0.48 - k * 0.12);
                    Poly(dc, Fill(Lit(leaf, 1.12, tint)), null, new(foot.X - r, foot.Y), top, new(foot.X + r * 0.1, foot.Y + r * 0.22));
                    Poly(dc, Fill(Lit(leaf, 0.66, tint)), null, new(foot.X + r * 0.1, foot.Y + r * 0.22), top, new(foot.X + r, foot.Y));
                }
            }));
        }

        if (s.House > 0)
        {
            double hx = HouseX, hz = HouseZ, y = H(hx, hz) + 0.005, a = 0.085, up = 0.11 * Step(0, 0.5, s.House), roof = 0.085 * Step(0.4, 1, s.House);
            parts.Add((v.Project(hx, y, hz).Depth - 0.12, () =>
            {
                Point P(double x, double h, double z) => v.Project(hx + x, y + h, hz + z).P;
                var walls = new List<(double Depth, Point[] Points, Color Colour, bool Window)>();
                void Side(double x0, double z0, double x1, double z1, double bright, bool window) => walls.Add((v.Project(hx + (x0 + x1) / 2, y, hz + (z0 + z1) / 2).Depth, [P(x0, -0.03, z0), P(x1, -0.03, z1), P(x1, up, z1), P(x0, up, z0)], Lit(Rgb(0xEFE3D0), bright, tint), window));
                Side(-a, -a, a, -a, 0.95, true); Side(a, -a, a, a, 0.72, true); Side(a, a, -a, a, 0.7, true); Side(-a, a, -a, -a, 1, true);
                foreach (var w in walls.OrderByDescending(w => w.Depth))
                {
                    Poly(dc, Fill(w.Colour), null, w.Points);
                    if (s.House < 0.6) continue;
                    Point In(double u, double t) { Vector across = w.Points[1] - w.Points[0], rise = w.Points[3] - w.Points[0]; return w.Points[0] + across * u + rise * t; }
                    Poly(dc, Fill(Mix(Rgb(0x55606E), Rgb(0xFFC65C), s.Sunset)), null, In(0.36, 0.5), In(0.66, 0.5), In(0.66, 0.8), In(0.36, 0.8));
                }
                if (roof <= 0) return;
                double e = a * 1.25;
                Point tip = P(0, up + roof, 0);
                (double X, double Z)[] corner = [(-e, -e), (e, -e), (e, e), (-e, e)];
                foreach (int k in Enumerable.Range(0, 4).OrderByDescending(k => v.Project(hx + (corner[k].X + corner[(k + 1) % 4].X) / 2, y, hz + (corner[k].Z + corner[(k + 1) % 4].Z) / 2).Depth))
                    Poly(dc, Fill(Lit(Rgb(0xC5553D), new[] { 1.05, 0.75, 0.7, 1.15 }[k], tint)), null, P(corner[k].X, up, corner[k].Z), tip, P(corner[(k + 1) % 4].X, up, corner[(k + 1) % 4].Z));
            }));
        }
        foreach (var part in parts.OrderByDescending(p => p.Depth)) part.Draw();
    }

    static void Sea(DrawingContext dc, View v, double alpha, double sunset)
    {
        if (alpha <= 0) return;
        for (int ring = 0; ring < 5; ring++)
        {
            double r = 1.5 - ring * 0.13;
            var points = Enumerable.Range(0, 72).Select(i => { double a = i * Math.PI / 36, k = r * (1 + (Noise(Math.Cos(a) * 2 + 5, Math.Sin(a) * 2 + ring) - 0.5) * 0.12); return v.Project(Math.Cos(a) * k, -0.02, Math.Sin(a) * k).P; }).ToArray();
            Poly(dc, Fill(Mix(Mix(Rgb(0x2B6C94), Rgb(0x3E5B8C), sunset), Mix(Rgb(0x8AD3D6), Rgb(0xF3B08A), sunset), ring / 5.0) with { A = (byte)(alpha * (ring == 0 ? 160 : 210)) }), null, points);
        }
    }

    static void Grid(DrawingContext dc, View v, double alpha)
    {
        if (alpha <= 0) return;
        for (int i = -10; i <= 10; i++)
        {
            Pen pen = i == 0 ? Line(Rgb(0x7A9A4A, alpha), 1.3) : Line(Rgb(0x5A5C63, alpha * 0.6));
            dc.DrawLine(pen, v.Project(i * 0.2, 0, -2).P, v.Project(i * 0.2, 0, 2).P);
            dc.DrawLine(i == 0 ? Line(Rgb(0xA8505A, alpha), 1.3) : pen, v.Project(-2, 0, i * 0.2).P, v.Project(2, 0, i * 0.2).P);
        }
    }

    static void Sky(DrawingContext dc, Rect r, double alpha, double sunset)
    {
        if (alpha <= 0) return;
        var b = new LinearGradientBrush(Mix(Rgb(0x6FA8D6), Rgb(0x3C3F73), sunset), Mix(Rgb(0xDDEBF2), Rgb(0xFFB37E), sunset), 90) { Opacity = alpha };
        dc.DrawRectangle(b, null, r);
        dc.DrawEllipse(new RadialGradientBrush(Rgb(0xFFF1CC, 0.95 * alpha), Rgb(0xFFD79A, 0)), null, new Point(r.X + r.Width * 0.77, r.Y + r.Height * Mix(0.12, 0.34, sunset)), 190, 190);
    }

    static Island Stage(double p) => new(Step(0.05, 0.32, p), Step(0.32, 0.58, p), Step(0.52, 0.80, p), Step(0.68, 0.84, p), Step(0.82, 1, p), 1 - Step(0.36, 0.62, p));

    // --- the four apps: plain, made-up layouts ---

    static void Frame(DrawingContext dc, uint back, string menu, string file)
    {
        Box(dc, 0, 0, Width, Height, back);
        Box(dc, 0, 0, Width, 34, 0x1D1E21);
        Write(dc, menu, 16, 8);
        Write(dc, file, Width / 2.0 - 60, 8, 13, 0x85868D);
    }

    static void Modelling(DrawingContext dc, double p)
    {
        Frame(dc, 0x2A2B2F, "File     Edit     Render     Window     Help", "island.blend");
        var area = new Rect(0, 34, 1280, 806);
        Island s = Stage(p);
        dc.PushClip(new RectangleGeometry(area));
        dc.DrawRectangle(new LinearGradientBrush(Rgb(0x3E4047), Rgb(0x2E3035), 90), null, area);
        Sky(dc, area, Step(0.78, 0.92, p), s.Sunset);
        var v = new View(0.5 + p * 1.15, 0.50, 1330, new Point(640, 500));
        Grid(dc, v, 1 - Step(0.72, 0.86, p));
        Sea(dc, v, Step(0.60, 0.76, p), s.Sunset);
        DrawIsland(dc, v, s);
        dc.Pop();
        for (int i = 0; i < 8; i++) Box(dc, 14, 60 + i * 44, 36, 36, i == (int)(p * 7.9) ? 0x4F76B8u : 0x3A3B41u, 6, 0.95);
        for (int i = 0; i < 8; i++) dc.DrawEllipse(null, Line(Rgb(0xD5D6DA), 1.6), new Point(32, 78 + i * 44), 4 + i % 3 * 2, 8 - i % 3 * 2);
        Write(dc, "Perspective", 66, 62, 13, 0xE0E1E5);
        Write(dc, $"Verts {(int)(2025 + s.Trees * 5400 + s.House * 96):N0}", 66, 82, 12, 0xA9AAB1);

        Box(dc, 1280, 34, 320, 866, 0x232428);
        Write(dc, "Scene", 1300, 50, 13, 0xE0E1E5, true);
        string[] items = ["Camera", "Sun", "Ground", "Water", "Trees", "House"];
        double[] from = [0, 0, 0.03, 0.6, 0.52, 0.68];
        int row = 0;
        for (int i = 0; i < items.Length; i++)
            if (p >= from[i]) { if (row == (int)(p * 5)) Box(dc, 1292, 76 + row * 26, 296, 24, 0x3C5A8C, 4); Box(dc, 1306, 83 + row * 26, 10, 10, i < 2 ? 0xC9A45Bu : 0x7FB069u, 3); Write(dc, items[i], 1326, 79 + row++ * 26); }
        Write(dc, "Properties", 1300, 270, 13, 0xE0E1E5, true);
        string[] names = ["Height", "Detail", "Shore", "Snow line", "Roughness", "Tree density", "Tree size", "Sun angle", "Warmth"];
        double[] values = [s.Height * 0.8, 0.3 + s.Height * 0.5, 0.45, s.Colour * 0.7, 0.62, s.Trees * 0.85, s.Trees * 0.5, 0.9 - s.Sunset * 0.7, s.Sunset * 0.8];
        for (int i = 0; i < names.Length; i++)
        {
            Write(dc, names[i], 1300, 302 + i * 34);
            Box(dc, 1420, 300 + i * 34, 164, 22, 0x33343A, 4);
            Box(dc, 1420, 300 + i * 34, 164 * values[i], 22, 0x4F76B8, 4);
            Write(dc, values[i].ToString("0.00", CultureInfo.InvariantCulture), 1546, 302 + i * 34, 12, 0xE0E1E5);
        }
        uint[] swatches = [0xE9D3A0, 0x7FB069, 0x4F8A55, 0x958E82, 0xF1F4F7, 0xC5553D];
        for (int i = 0; i < swatches.Length; i++) if (s.Colour > i / 7.0) Box(dc, 1300 + i * 48, 630, 40, 40, swatches[i], 6);
        Box(dc, 0, 840, 1280, 60, 0x1F2023);
        for (int i = 0; i < 25; i++) { Box(dc, 60 + i * 48, 862, 1, 24, 0x3A3B41); Write(dc, (i * 10).ToString(), 64 + i * 48, 846, 11, 0x77787F); }
        Box(dc, 60 + p * 1150, 846, 3, 48, 0x5B8DD9);
    }

    static void Nodes(DrawingContext dc, double p)
    {
        Frame(dc, 0x26272B, "File     Edit     Render     Windows     Help", "terrain_v" + (int)(3 + p * 9) + ".hip");
        var area = new Rect(0, 34, 1000, 866);
        dc.PushClip(new RectangleGeometry(area));
        dc.DrawRectangle(new LinearGradientBrush(Rgb(0x23252C), Rgb(0x15161A), 90), null, area);
        var v = new View(-0.6 + p * 0.9, 0.62, 1080, new Point(500, 500));
        Grid(dc, v, 0.7);
        DrawIsland(dc, v, new Island(Step(0, 0.75, p) * 1.15, Step(0.15, 0.7, p), 0, 0, 0, 1 - 0.5 * p, Terrain: true));
        dc.Pop();
        Box(dc, 1000, 34, 600, 866, 0x1E1F23);
        for (int i = 0; i < 15; i++) for (int j = 0; j < 21; j++) Box(dc, 1020 + i * 40, 54 + j * 40, 2, 2, 0x33343A);
        (string Name, double X, double Y, int From, uint Colour)[] nodes =
        [
            ("grid", 1230, 90, -1, 0x6F8FAF), ("noise_large", 1230, 180, 0, 0x8FA67A), ("noise_detail", 1400, 270, 1, 0x8FA67A), ("mask_shore", 1070, 270, 1, 0xB59A6A), ("blend", 1230, 370, 2, 0xA98BB8),
            ("erode", 1230, 460, 4, 0xB07F8C), ("slope_mask", 1410, 550, 5, 0xB59A6A), ("colour_ramp", 1230, 640, 5, 0x6FA3A0), ("scatter", 1410, 740, 7, 0x8FA67A), ("OUT", 1230, 800, 7, 0xFF7A45),
        ];
        int shown = 1 + (int)(p * 9.99);
        for (int i = 0; i < shown; i++)
            if (nodes[i].From >= 0)
            {
                var (a, b) = (nodes[nodes[i].From], nodes[i]);
                var g = Geometry.Parse(FormattableString.Invariant($"M{a.X + 60},{a.Y + 34} C{a.X + 60},{a.Y + 80} {b.X + 60},{b.Y - 46} {b.X + 60},{b.Y}"));
                dc.DrawGeometry(null, Line(Rgb(0x8A8B92), 2), g);
            }
        if (shown > 4) dc.DrawGeometry(null, Line(Rgb(0x8A8B92), 2), Geometry.Parse("M1130,304 C1130,350 1270,324 1270,370"));
        for (int i = 0; i < shown; i++)
        {
            var n = nodes[i];
            if (i == shown - 1) dc.DrawRoundedRectangle(null, Line(Rgb(0xFFD27A), 2), new Rect(n.X - 4, n.Y - 4, 128, 42), 9, 9);
            Box(dc, n.X, n.Y, 120, 34, n.Colour, 6);
            Write(dc, n.Name, n.X + 12, n.Y + 8, 13, 0x15161A, true);
        }
    }

    static void PaintingApp(DrawingContext dc, double p, BitmapSource canvas)
    {
        Frame(dc, 0x3A3B3F, "File     Edit     View     Image     Layer     Filter", "valley.kra");
        Box(dc, 0, 34, 56, 866, 0x26272B);
        for (int i = 0; i < 14; i++) Box(dc, 12, 50 + i * 42, 32, 32, i == 3 ? 0x4F76B8u : 0x34353A, 6);
        var place = new Rect(96, 74, 1150, 780);
        Box(dc, place.X + 6, place.Y + 8, place.Width, place.Height, 0x1B1C1F);
        dc.DrawImage(canvas, place);
        Box(dc, 1290, 34, 310, 866, 0x26272B);
        for (int i = 0; i < 48; i++)
        {
            double a = i * Math.PI / 24, r = 92, h = i / 48.0 * 6;
            Color c = Color.FromRgb((byte)(255 * Math.Clamp(Math.Abs(h - 3) - 1, 0, 1)), (byte)(255 * Math.Clamp(2 - Math.Abs(h - 2), 0, 1)), (byte)(255 * Math.Clamp(2 - Math.Abs(h - 4), 0, 1)));
            dc.DrawEllipse(Fill(Mix(c, Rgb(0x808080), 0.2)), null, new Point(1445 + Math.Cos(a) * r, 160 + Math.Sin(a) * r), 9, 9);
        }
        dc.DrawEllipse(Fill(Mix(Rgb(0x3C4F7A), Rgb(0xF3A66B), p)), null, new Point(1445, 160), 48, 48);
        Write(dc, "Brush size", 1310, 286); Box(dc, 1400, 286, 180, 18, 0x34353A, 4); Box(dc, 1400, 286, 180 * Mix(0.95, 0.08, p), 18, 0x4F76B8, 4);
        Write(dc, "Opacity", 1310, 314); Box(dc, 1400, 314, 180, 18, 0x34353A, 4); Box(dc, 1400, 314, 180 * Mix(0.5, 0.85, p), 18, 0x4F76B8, 4);
        Write(dc, "Layers", 1310, 360, 13, 0xE0E1E5, true);
        string[] layers = ["Sketch", "Sky", "Far hills", "Near hills", "Lake", "Trees", "Light", "Details"];
        int count = 1 + (int)(p * 7.99);
        for (int i = 0; i < count; i++)
        {
            double y = 388 + (count - 1 - i) * 46;
            Box(dc, 1304, y, 284, 42, i == count - 1 ? 0x3C5A8Cu : 0x303136, 5);
            Box(dc, 1312, y + 6, 46, 30, new uint[] { 0xDADADA, 0xF0A878, 0x7A6D94, 0x4A4A72, 0x9A7A8C, 0x2B3048, 0xFFD9A0, 0xF6E7CF }[i], 3);
            Write(dc, layers[i], 1370, y + 12);
        }
    }

    static void Motion(DrawingContext dc, double p)
    {
        Frame(dc, 0x232327, "File     Edit     Composition     Layer     Effect", "title.aep");
        var view = new Rect(320, 60, 960, 540);
        Box(dc, 0, 34, 300, 580, 0x1C1D20);
        Write(dc, "Project", 16, 48, 13, 0xE0E1E5, true);
        string[] files = ["island_render", "title", "glow", "clouds", "music.wav"];
        for (int i = 0; i < files.Length; i++) if (p * 6 >= i) { Box(dc, 16, 80 + i * 28, 14, 14, new uint[] { 0x6F8FAF, 0xB59A6A, 0xA98BB8, 0x6FA3A0, 0x8FA67A }[i], 3); Write(dc, files[i], 40, 78 + i * 28); }
        dc.PushClip(new RectangleGeometry(view));
        Sky(dc, view, 1, 1);
        var v = new View(1.65 + p * 0.25, 0.42, 960, new Point(800, 420));
        Sea(dc, v, 1, 1);
        DrawIsland(dc, v, new Island(1, 1, 1, 1, 1, 0));
        double text = Step(0.15, 0.5, p), gap = Mix(80, 34, text);
        const string word = "ISLAND";
        for (int i = 0; i < word.Length; i++)
        {
            double show = Step(0.12 + i * 0.05, 0.32 + i * 0.05, p);
            var f = new FormattedText(word[i].ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, 74, Fill(0xFFFFFF, show), 1);
            dc.DrawText(f, new Point(800 + (i - 2.5) * (50 + gap) - f.Width / 2, 92 + (1 - show) * 60));
        }
        Box(dc, 800 - 230 * Step(0.5, 0.75, p), 196, 460 * Step(0.5, 0.75, p), 3, 0xFF7A45);
        dc.Pop();
        Box(dc, 1300, 34, 300, 580, 0x1C1D20);
        Write(dc, "Effects", 1316, 48, 13, 0xE0E1E5, true);
        for (int i = 0; i < 9; i++) { Write(dc, new[] { "Position", "Scale", "Tracking", "Opacity", "Glow", "Blur", "Tint", "Grain", "Vignette" }[i], 1316, 82 + i * 34); Box(dc, 1420, 82 + i * 34, 160, 18, 0x303136, 4); Box(dc, 1420, 82 + i * 34, 160 * Step(i * 0.08, 0.3 + i * 0.08, p) * (0.4 + Hash(i, 3) * 0.6), 18, 0xA98BB8, 4); }
        Box(dc, 0, 626, Width, 274, 0x1C1D20);
        (string Name, double From, double To, uint Colour)[] layers = [("Title", 0.10, 0.92, 0xB59A6A), ("Underline", 0.34, 0.92, 0xFF7A45), ("Glow", 0.22, 0.80, 0xA98BB8), ("Clouds", 0, 0.70, 0x6FA3A0), ("Island", 0, 1, 0x6F8FAF), ("Music", 0, 1, 0x8FA67A)];
        for (int i = 0; i < layers.Length; i++)
        {
            double y = 664 + i * 38, grow = Step(i * 0.1, 0.25 + i * 0.1, p);
            if (grow <= 0) continue;
            Write(dc, layers[i].Name, 20, y + 5);
            Box(dc, 320 + layers[i].From * 1250, y, (layers[i].To - layers[i].From) * 1250 * grow, 28, layers[i].Colour, 4, 0.85);
            for (int k = 0; k < 7; k++) { double x = 340 + (layers[i].From + 0.06 + k * 0.09 + Hash(i, k) * 0.03) * 1250; if (Step(0.3, 0.9, p) * 7 > k && x < 320 + layers[i].To * 1250 - 20) Poly(dc, Fill(0xFFFFFF, 0.9), null, new(x - 5, y + 14), new(x, y + 9), new(x + 5, y + 14), new(x, y + 19)); }
        }
        Box(dc, 320 + (p * 3 % 1) * 1250, 636, 2, 264, 0x5B8DD9);
    }

    /// <summary>A sunset valley painted with thousands of strokes, from broad to fine.</summary>
    sealed class Painting
    {
        const int W = 1150, H = 780, Strokes = 15000;
        readonly RenderTargetBitmap canvas = new(W, H, 96, 96, PixelFormats.Pbgra32);
        readonly Random random = new(7);
        int done;

        public BitmapSource At(double p)
        {
            var v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen())
            {
                if (done == 0)
                {
                    dc.DrawRectangle(Fill(0xEFEAE0), null, new Rect(0, 0, W, H));
                    foreach (int hill in new[] { 0, 1, 2 }) // the sketch
                        for (int x = 0; x < W; x += 6) dc.DrawLine(Line(Rgb(0x55504A, 0.55), 2), new(x, Ridge(hill, x / (double)W) * H + random.NextDouble() * 3), new(x + 8, Ridge(hill, (x + 8) / (double)W) * H + random.NextDouble() * 3));
                    dc.DrawEllipse(null, Line(Rgb(0x55504A, 0.5), 2), new Point(W * 0.64, H * 0.36), 46, 46);
                    done = 1;
                }
                int until = (int)(Math.Pow(p, 1.7) * Strokes);
                for (; done < until; done++)
                {
                    double t = done / (double)Strokes, size = 78 * Math.Pow(1 - t, 2.4) + 4.2;
                    double x = random.NextDouble(), y = random.NextDouble();
                    Color c = Target(x, y);
                    double shift = (random.NextDouble() - 0.5) * (22 - 12 * t);
                    c = Color.FromArgb((byte)(150 + 85 * t), (byte)Math.Clamp(c.R + shift, 0, 255), (byte)Math.Clamp(c.G + shift, 0, 255), (byte)Math.Clamp(c.B + shift * 0.8, 0, 255));
                    double angle = y < 0.42 ? random.NextDouble() * 16 - 8 : y > 0.72 ? random.NextDouble() * 6 - 3 : random.NextDouble() * 70 - 35;
                    dc.PushTransform(new RotateTransform(angle, x * W, y * H));
                    dc.DrawEllipse(Fill(c), null, new Point(x * W, y * H), size * 1.7, size * 0.55);
                    dc.Pop();
                }
            }
            canvas.Render(v);
            var copy = new WriteableBitmap(canvas);
            copy.Freeze();
            return copy;
        }

        static double Ridge(int hill, double x) => hill switch
        {
            0 => 0.50 - 0.20 * Rough(x * 3.2 + 2, 1) - 0.10 * Math.Exp(-Math.Pow((x - 0.26) * 6, 2)),
            1 => 0.62 - 0.20 * Rough(x * 4 + 9, 4) - 0.07 * Math.Exp(-Math.Pow((x - 0.88) * 5, 2)),
            _ => 0.74 - 0.12 * Rough(x * 5 + 20, 8),
        };

        static Color Target(double x, double y)
        {
            const double lake = 0.72;
            if (y > lake && y < 0.90 + 0.04 * Math.Sin(x * 9)) // the lake mirrors what is above it, darker
                return Mix(Target(x + Math.Sin(y * 160) * 0.006, lake - (y - lake) * 1.7), Rgb(0x39406B), 0.28);
            if (y >= lake) return Mix(Rgb(0x20263C), Rgb(0x4A3B4C), Rough(x * 14, y * 14));
            double trees = 0.725 - 0.075 * Math.Pow(Math.Abs(Math.Sin(x * 74 + Rough(x * 30, 2) * 5)), 2.2) * (0.5 + Rough(x * 8, 3)) - 0.02;
            if (y > trees && (x < 0.34 || x > 0.8 || y > 0.70)) return Mix(Rgb(0x1B2238), Rgb(0x333A56), Rough(x * 30, y * 30));
            if (y > Ridge(2, x)) return Mix(Rgb(0x3D3E66), Rgb(0x5C4C73), (y - 0.6) * 5 + Rough(x * 20, y * 20) * 0.4);
            if (y > Ridge(1, x)) return Mix(Rgb(0x6A5786), Rgb(0xA36F8C), (y - Ridge(1, x)) * 5 + Rough(x * 18, y * 18) * 0.35 - 0.1);
            if (y > Ridge(0, x)) return Mix(Rgb(0xA77D9C), Rgb(0xE6A08C), (y - Ridge(0, x)) * 6);
            double sun = Math.Sqrt(Math.Pow((x - 0.64) * 1.47, 2) + Math.Pow(y - 0.36, 2));
            Color sky = Mix(Mix(Rgb(0x47569A), Rgb(0xD989A0), y * 2.6), Rgb(0xFFC27A), y * 3 - 0.75);
            double cloud = Rough(x * 5, y * 16 + 3);
            sky = Mix(sky, Mix(Rgb(0xFFD9B0), Rgb(0xF09A9A), y * 2), Math.Clamp((cloud - 0.5) * 5, 0, 0.8));
            return sun < 0.062 ? Rgb(0xFFF6DC) : Mix(Rgb(0xFFE3A8), sky, Math.Sqrt(sun) * 1.6 - 0.25);
        }
    }
}
