using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WorkLapse.Core;

namespace WorkLapse.Viewer;

sealed record TimelineRow(string App, Brush Colour, List<Session> Sessions, string Hours);

/// <summary>What Export and Delete apply to. App null means every app.</summary>
sealed record Selection(string? App, DateTime Start, DateTime End, string Label);

/// <summary>
/// One row per app, one block per session. Drag to scrub, click a block or an app name to select,
/// drag along the times (or hold Shift) to select any range.
/// </summary>
sealed class Timeline : FrameworkElement
{
    const double NameWidth = 130, HoursWidth = 84, RowHeight = 30, RulerHeight = 30, Block = 16;
    static readonly Brush Text = Frozen(0xE8E8EA), Muted = Frozen(0x9A9BA1), Accent = Frozen(0xFF7A45), Lane = Frozen(0x1A1B1E), Shade = Frozen(0xE8E8EA, 26);
    static readonly Typeface Face = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    readonly DrawingVisual content = new(), playhead = new();

    List<TimelineRow> rows = [];
    TimeMap map = TimeMap.Even(DateTime.Today, DateTime.Today.AddDays(1));
    Selection? selection;
    DateTime? position;
    bool severalDays, moved, ranging;
    Point? pressed;

    public event Action<DateTime>? Scrubbed;
    public event Action<Session>? SessionClicked;
    public event Action<string>? AppClicked;
    public event Action<DateTime, DateTime>? RangeSelected;
    public event Action? EmptyClicked;

    public Timeline()
    {
        AddVisualChild(content);
        AddVisualChild(playhead);
        ClipToBounds = true;
        SizeChanged += (_, _) => Redraw();
    }

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? content : playhead;
    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 800 : available.Width, rows.Count * RowHeight + RulerHeight);
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    public bool IsDragging => pressed is not null;

    public void Set(List<TimelineRow> newRows, TimeMap newMap, Selection? newSelection, bool manyDays)
    {
        (rows, map, selection, severalDays) = (newRows, newMap, newSelection, manyDays);
        InvalidateMeasure();
        Redraw();
    }

    public void MoveTo(DateTime? time) { position = time; DrawPlayhead(); }

    double TrackWidth => Math.Max(50, ActualWidth - NameWidth - HoursWidth);
    double X(DateTime t) => NameWidth + map.ToX(t) * TrackWidth;
    DateTime TimeAt(double x) => map.ToTime(Math.Clamp((x - NameWidth) / TrackWidth, 0, 1));

    void Redraw()
    {
        using DrawingContext dc = content.RenderOpen();
        if (ActualWidth < 1 || rows.Count == 0) { DrawPlayhead(); return; }
        double bottom = rows.Count * RowHeight;
        for (int r = 0; r < rows.Count; r++)
        {
            TimelineRow row = rows[r];
            double top = r * RowHeight + (RowHeight - Block) / 2;
            bool dimRow = selection is { App: { } a } && a != row.App;
            Write(dc, row.App, 0, r * RowHeight + RowHeight / 2, NameWidth - 12, dimRow ? Muted : Text);
            Write(dc, row.Hours, ActualWidth, r * RowHeight + RowHeight / 2, HoursWidth, Muted, right: true);
            foreach (TimeMap.Piece p in map.Pieces)
                dc.DrawRoundedRectangle(Lane, null, new Rect(NameWidth + p.From * TrackWidth, top, Math.Max(1, (p.To - p.From) * TrackWidth), Block), 3, 3);
            foreach (Session s in row.Sessions)
            {
                double x0 = X(s.Start), x1 = Math.Max(x0 + 3, X(s.End));
                bool dim = selection is not null && (dimRow || s.End < selection.Start || s.Start > selection.End);
                dc.PushOpacity(dim ? 0.3 : 1);
                dc.DrawRoundedRectangle(row.Colour, null, new Rect(x0, top, x1 - x0, Block), 3, 3);
                dc.Pop();
            }
        }
        if (selection is not null)
        {
            double x0 = X(selection.Start), x1 = Math.Max(x0 + 2, X(selection.End));
            dc.DrawRoundedRectangle(Shade, null, new Rect(x0, 0, x1 - x0, bottom + 4), 3, 3);
        }
        DrawTimes(dc, bottom + 6);
        DrawPlayhead();
    }

    void DrawTimes(DrawingContext dc, double y)
    {
        // Labels at even steps, plus where each piece starts when breaks are removed.
        double total = map.Pieces.Sum(p => (p.End - p.Start).TotalHours);
        double perLabel = total * 76 / TrackWidth;
        double step = new[] { 0.25, 0.5, 1, 2, 3, 6, 12 }.FirstOrDefault(s => s >= perLabel, 24);
        var labels = new List<(double X, string Text)>();
        DateTime lastDay = default;
        foreach (TimeMap.Piece p in map.Pieces)
        {
            if (map.Pieces.Count > 1 && !severalDays) labels.Add((NameWidth + p.From * TrackWidth, Words.Time(p.Start)));
            if (severalDays && p.Start.Date != lastDay) { labels.Add((NameWidth + p.From * TrackWidth, Words.Date(p.Start))); lastDay = p.Start.Date; }
            DateTime t = p.Start.Date.AddHours(Math.Ceiling(p.Start.TimeOfDay.TotalHours / step) * step);
            for (int i = 0; t <= p.End && i < 2000; t = t.AddHours(step), i++)
            {
                if (!severalDays) labels.Add((X(t), Words.Hour(t)));
                else if (t.TimeOfDay == TimeSpan.Zero && t.Date != lastDay) { labels.Add((X(t), Words.Date(t))); lastDay = t.Date; }
            }
        }
        double free = NameWidth - 1;
        foreach (var (x, text) in labels.OrderBy(l => l.X))
        {
            FormattedText f = Format(text, Muted);
            double left = Math.Min(x, ActualWidth - HoursWidth - f.Width);
            if (left < free) continue;
            dc.DrawText(f, new Point(left, y));
            free = left + f.Width + 16;
        }
    }

    void DrawPlayhead()
    {
        using DrawingContext dc = playhead.RenderOpen();
        if (position is not { } t || rows.Count == 0) return;
        double x = Math.Round(X(t)), bottom = rows.Count * RowHeight;
        dc.DrawRectangle(Accent, null, new Rect(x - 1, 0, 2, bottom));
        dc.DrawEllipse(Accent, null, new Point(x, bottom), 4, 4);
    }

    void Write(DrawingContext dc, string text, double x, double middle, double width, Brush brush, bool right = false)
    {
        FormattedText f = Format(text, brush);
        f.MaxTextWidth = width;
        f.MaxLineCount = 1;
        f.Trimming = TextTrimming.CharacterEllipsis;
        if (right) { f.TextAlignment = TextAlignment.Right; x -= width; }
        dc.DrawText(f, new Point(x, middle - f.Height / 2));
    }

    FormattedText Format(string text, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 13, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (rows.Count == 0) return;
        Point p = e.GetPosition(this);
        pressed = p;
        moved = false;
        bool onTrack = p.X >= NameWidth;
        ranging = onTrack && (p.Y > rows.Count * RowHeight || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point p = e.GetPosition(this);
        Cursor = p.X < NameWidth ? (p.Y < rows.Count * RowHeight ? Cursors.Hand : null) : p.Y > rows.Count * RowHeight ? Cursors.SizeWE : null;
        if (pressed is not { } start || start.X < NameWidth) return;
        if (!moved && Math.Abs(p.X - start.X) < 4) return;
        moved = true;
        if (ranging) RangeSelected?.Invoke(TimeAt(Math.Min(start.X, p.X)), TimeAt(Math.Max(start.X, p.X)));
        else Scrubbed?.Invoke(TimeAt(p.X));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (pressed is not { } start) return;
        pressed = null;
        ReleaseMouseCapture();
        if (moved) return;
        int r = (int)(start.Y / RowHeight);
        if (r >= rows.Count) { EmptyClicked?.Invoke(); return; }
        if (start.X < NameWidth) { AppClicked?.Invoke(rows[r].App); return; }
        Session? hit = rows[r].Sessions.FirstOrDefault(s => start.X >= X(s.Start) - 2 && start.X <= Math.Max(X(s.Start) + 3, X(s.End)) + 2);
        if (hit is null) EmptyClicked?.Invoke(); else SessionClicked?.Invoke(hit);
        Scrubbed?.Invoke(TimeAt(start.X));
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => pressed = null;

    static SolidColorBrush Frozen(uint rgb, byte alpha = 255)
    {
        var b = new SolidColorBrush(Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        b.Freeze();
        return b;
    }

    static readonly Brush[] Palette = [Frozen(0x6F8FAF), Frozen(0x8FA67A), Frozen(0xA98BB8), Frozen(0xB59A6A), Frozen(0x6FA3A0), Frozen(0xB07F8C), Frozen(0x8C8FA8), Frozen(0x9C9C7A)];

    // In preset order. Apps often used together get different colours.
    static readonly int[] PresetColours = [0, 1, 5, 6, 7, 4, 3, 6, 2, 4, 5, 7, 4, 3, 5, 6, 7, 0, 1, 2];

    /// <summary>A muted colour that stays the same for an app, by its place in the settings list.</summary>
    public static Brush ColourOf(string app, Settings settings)
    {
        int i = settings.Apps.FindIndex(a => AppPresets.FolderName(a.Name).Equals(app, StringComparison.OrdinalIgnoreCase));
        return Palette[i < 0 ? app.Length % Palette.Length : i < PresetColours.Length ? PresetColours[i] : i % Palette.Length];
    }
}
