using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WorkLapse.Core;
using WorkLapse.Viewer;

static partial class Shots
{
    static readonly DateTime Morning = DateTime.Today.AddHours(9.15);

    /// <summary>
    /// Makes the pictures in docs/images: the real window, with drawn sample work in it. ffmpeg turns the numbered
    /// frames into the two animations; docs/images/README.md has the commands.
    /// </summary>
    static void Showcase()
    {
        var art = new Dictionary<string, int> { ["Blender"] = 150, ["Houdini"] = 60, ["Krita"] = 80, ["After Effects"] = 40 };
        string drawn = Path.Combine(AppPaths.Data, "Art");
        Parallel.ForEach(art, a => { if (!Directory.Exists(Path.Combine(drawn, a.Key))) SampleArt.Make(a.Key, Path.Combine(drawn, a.Key), a.Value); });

        // A few days of work. Each app's picture moves on with the time spent in it.
        if (Directory.Exists(AppPaths.DefaultCaptures)) Directory.Delete(AppPaths.DefaultCaptures, true);
        void Work(string app, DateTime start, double minutes, double from, double to)
        {
            int n = (int)(minutes * 3);
            for (int i = 0; i < n; i++)
            {
                DateTime t = start.AddSeconds(i * 20);
                string folder = Path.Combine(AppPaths.DefaultCaptures, Naming.DayFolder(t, 4), app);
                Directory.CreateDirectory(folder);
                int picture = (int)Math.Round((from + (to - from) * i / (n - 1)) * (art[app] - 1));
                if (!CreateHardLinkW(Path.Combine(folder, Naming.FileName(t, 'A')), Path.Combine(drawn, app, $"{picture:000}.jpg"), 0)) throw new Exception("link failed");
            }
        }
        DateTime d = DateTime.Today;
        Work("Houdini", Morning, 65, 0.3, 1);
        Work("Blender", d.AddHours(10.4), 120, 0, 0.55);
        Work("Krita", d.AddHours(13.3), 50, 0.2, 1);
        Work("Blender", d.AddHours(14.3), 110, 0.55, 1);
        Work("After Effects", d.AddHours(16.4), 55, 0, 1);
        Work("Krita", d.AddDays(-1).AddHours(10), 130, 0, 0.6); Work("Houdini", d.AddDays(-1).AddHours(14), 160, 0, 0.3);
        Work("Krita", d.AddDays(-2).AddHours(11), 90, 0, 0.5); Work("Blender", d.AddDays(-2).AddHours(15), 140, 0, 0.7);
        Work("After Effects", d.AddDays(-4).AddHours(13), 75, 0, 1); Work("Houdini", d.AddDays(-4).AddHours(19), 100, 0, 1);
        new Settings { Sounds = false, CheckForUpdates = false }.Repaired().Save();

        MainWindow w = Open();
        foreach (AppEntry a in w.Settings.Apps) a.Exes = ["*"]; // or Export would mention apps that are open on this PC
        Until(() => Find<Image>(w, "Preview").Source is not null, 5000);
        var line = Find<Timeline>(w, "Line");
        var preview = Find<Image>(w, "Preview");
        void Scrub(DateTime t) { object? old = preview.Source; Raise(line, "Scrubbed", t); Until(() => preview.Source != old, 60); }
        UIElement Card() => Find<Border>(w, "Card").Child;

        Scrub(d.AddHours(15.95)); Wait(500);
        Nice(w, "day");
        Session session = Sessions.Group(Library.Scan(AppPaths.DefaultCaptures), TimeSpan.FromMinutes(15), 4).First(s => s.App == "Blender" && s.Start.Hour == 14);
        Raise(line, "SessionClicked", session); Wait(400);
        Click(w, "ExportButton"); Wait(300);
        Nice(w, "export");
        w.CloseCard(); Click(w, "ClearButton");
        Find<RadioButton>(w, "WeekView").IsChecked = true; Wait(300);
        Scrub(d.AddDays(-1).AddHours(12)); Wait(400);
        Nice(w, "week");
        Find<RadioButton>(w, "AppsView").IsChecked = true; Wait(1000);
        double height = w.Height;
        w.Height = 640; Wait(200);
        Nice(w, "apps");
        w.Height = height;

        // Settings, without this PC's own folder and apps
        string folderHere = w.Settings.CapturesFolder;
        w.Settings.CapturesFolder = @"C:\Users\You\Pictures\Worklapse";
        var page = new SettingsPage(w);
        w.Settings.CapturesFolder = folderHere;
        typeof(SettingsPage).GetField("installed", BindingFlags)!.SetValue(page, new HashSet<string> { "Blender", "Houdini", "Krita", "After Effects", "Photoshop" });
        w.ShowPage(page); Wait(500);
        Nice(w, "settings");
        w.ShowPage(null);

        // The animation: open an app, scrub, play, export
        string frames = Path.Combine(output, "tour");
        if (Directory.Exists(frames)) Directory.Delete(frames, true);
        Directory.CreateDirectory(frames);
        int number = 0;
        Point mouse = new(820, 420);
        void Keep(int times = 1) { for (int i = 0; i < times; i++) Picture(w, Path.Combine(frames, $"{number++:000}.png"), 0.8, mouse, 0); }
        void MoveMouse(Point to, int steps) { Point a = mouse; for (int i = 1; i <= steps; i++) { double k = i / (double)steps; k = k * k * (3 - 2 * k); mouse = a + (to - a) * k; Keep(); } }
        Point Middle(FrameworkElement e) => e.TransformToAncestor((Visual)w.Content).Transform(new Point(e.ActualWidth / 2, e.ActualHeight / 2));
        double X(DateTime t) => line.TransformToAncestor((Visual)w.Content).Transform(new Point((double)typeof(Timeline).GetMethod("X", BindingFlags)!.Invoke(line, [t])!, 0)).X;

        Keep(9);
        MoveMouse(Middle(Find<RadioButton>(w, "DayView")), 9); Keep(2);
        Find<RadioButton>(w, "DayView").IsChecked = true; Wait(200);
        double row = Middle(line).Y;
        Scrub(d.AddHours(10.42)); Wait(300); Keep(2);
        MoveMouse(new Point(X(d.AddHours(10.42)), row), 7);
        for (int i = 0; i <= 44; i++)
        {
            double k = i / 44.0; k = k * k * (3 - 2 * k);
            DateTime t = d.AddHours(10.42) + TimeSpan.FromHours(5.6 * k);
            Scrub(t); Wait(30);
            mouse = new Point(X(t), row);
            Keep();
        }
        Keep(6);
        Raise(line, "SessionClicked", session); Wait(300);
        MoveMouse(Middle(Find<Button>(w, "ExportButton")), 9); Keep(2);
        Click(w, "ExportButton"); Wait(300);
        Button go = Inside<Button>(Card()).Single(b => b.Content as string == "Export");
        MoveMouse(Middle(go), 8); Keep(14);
        w.Close();

        // The program's own icon and its tray looks
        foreach (IconLook look in Enum.GetValues<IconLook>()) SaveIcon(look, 96, $"tray-{look.ToString().ToLowerInvariant()}");
        SaveIcon(IconLook.Recording, 256, "logo");
        Banner(Path.Combine(output, "logo.png"), Path.Combine(output, "day.png"));
        Console.WriteLine($"{number} frames");
    }

    /// <summary>1280 x 640, the size GitHub asks for when a link to the project is shared.</summary>
    static void Banner(string logo, string window)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            BitmapImage Load(string f) => new(new Uri(Path.GetFullPath(f)));
            void Write(string text, double y, double size, uint colour, FontWeight weight) =>
                dc.DrawText(new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal), size,
                    new SolidColorBrush(Color.FromRgb((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour)), 1), new Point(72, y));
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1C, 0x1D, 0x22), Color.FromRgb(0x0D, 0x0E, 0x10), 45), null, new Rect(0, 0, 1280, 640));
            dc.DrawImage(Load(logo), new Rect(72, 150, 84, 84));
            Write("WorkLapse", 256, 64, 0xF2F2F4, FontWeights.SemiBold);
            Write("Automatic timelapses of your", 350, 27, 0xA9AAB1, FontWeights.Normal);
            Write("creative work, on Windows.", 386, 27, 0xA9AAB1, FontWeights.Normal);
            dc.DrawImage(Load(window), new Rect(540, 90, 920, 587));
        }
        var picture = new RenderTargetBitmap(1280, 640, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        Save(picture, Path.Combine(output, "social-preview.png"));
    }

    static void SaveIcon(IconLook look, int size, string name)
    {
        uint[] pixels = IconArt.Draw(size, look);
        Save(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4), Path.Combine(output, name + ".png"));
    }

    static void Nice(MainWindow w, string name) => Picture(w, Path.Combine(output, name + ".png"), 1.5, null, 12);

    /// <summary>The window's content with round corners and, if asked, a mouse pointer. The Recorder is shown as it looks while working.</summary>
    static void Picture(MainWindow w, string file, double scale, Point? mouse, double round)
    {
        foreach (Window x in Application.Current.Windows) if (x.Left > -20000) throw new Exception("a test window is on the screen");
        Find<TextBlock>(w, "RecorderText").Text = "Ready";
        Find<System.Windows.Shapes.Ellipse>(w, "RecorderDot").Opacity = 1;
        w.UpdateLayout();
        var content = (FrameworkElement)w.Content;
        var area = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
        var whole = new RenderTargetBitmap((int)(area.Width * scale), (int)(area.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        whole.Render(content);
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(area, round, round));
            dc.DrawRectangle(w.Background, null, area);
            dc.DrawImage(whole, area);
            if (mouse is { } m)
            {
                dc.PushTransform(new MatrixTransform(1.5, 0, 0, 1.5, m.X, m.Y));
                dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1), Geometry.Parse("M0,0 L0,16 L3.7,12.6 L6.2,18.4 L8.6,17.4 L6.1,11.7 L11.2,11.7 Z"));
                dc.Pop();
            }
            dc.Pop();
            if (round > 0) dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0x3A, 0x3B, 0x41)), 1), Rect.Inflate(area, -0.5, -0.5), round, round);
        }
        var picture = new RenderTargetBitmap(whole.PixelWidth, whole.PixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(visual);
        Save(picture, file);
    }

    static void Save(BitmapSource picture, string file)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream f = File.Create(file);
        png.Save(f);
    }
}
