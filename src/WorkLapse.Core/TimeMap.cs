namespace WorkLapse.Core;

/// <summary>Turns times into positions from 0 to 1 and back, either evenly or with the breaks taken out.</summary>
public sealed class TimeMap
{
    public readonly record struct Piece(DateTime Start, DateTime End, double From, double To);
    public IReadOnlyList<Piece> Pieces { get; }

    TimeMap(List<Piece> pieces) => Pieces = pieces;

    public static TimeMap Even(DateTime start, DateTime end) =>
        new([new Piece(start, end > start ? end : start.AddMinutes(1), 0, 1)]);

    public static TimeMap WithoutGaps(IEnumerable<(DateTime Start, DateTime End)> busy)
    {
        var merged = new List<(DateTime Start, DateTime End)>();
        foreach (var (start, end) in busy.OrderBy(b => b.Start))
        {
            DateTime padded = end - start < TimeSpan.FromSeconds(30) ? start.AddSeconds(30) : end;
            if (merged.Count > 0 && start <= merged[^1].End)
            {
                if (padded > merged[^1].End) merged[^1] = (merged[^1].Start, padded);
            }
            else merged.Add((start, padded));
        }
        if (merged.Count == 0) return Even(DateTime.Today, DateTime.Today.AddDays(1));
        double gap = merged.Count == 1 ? 0 : Math.Min(0.008, 0.2 / (merged.Count - 1));
        double scale = (1 - gap * (merged.Count - 1)) / merged.Sum(m => (m.End - m.Start).TotalSeconds);
        var pieces = new List<Piece>();
        double x = 0;
        foreach (var (start, end) in merged)
        {
            double width = (end - start).TotalSeconds * scale;
            pieces.Add(new Piece(start, end, x, x + width));
            x += width + gap;
        }
        return new TimeMap(pieces);
    }

    public double ToX(DateTime time)
    {
        double before = 0;
        foreach (Piece p in Pieces)
        {
            if (time < p.Start) return before;
            if (time <= p.End) return p.From + (p.To - p.From) * ((time - p.Start) / (p.End - p.Start));
            before = p.To;
        }
        return before;
    }

    public DateTime ToTime(double x)
    {
        Piece last = Pieces[0];
        if (x <= last.From) return last.Start;
        foreach (Piece p in Pieces)
        {
            if (x < p.From) return x - last.To < p.From - x ? last.End : p.Start;
            if (x <= p.To) return p.Start + (p.End - p.Start) * ((x - p.From) / (p.To - p.From));
            last = p;
        }
        return last.End;
    }
}
