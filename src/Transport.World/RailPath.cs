using System.Collections.Immutable;

namespace Transport.World;

// Horizontal coordinates in metres, headings in radians. Positive curvature turns toward +Y.
// Height of the rails at a distance from the start of a track. Between two such places track climbs evenly.
public readonly record struct HeightPoint(long AtMm, long HeightMm)
{
    // The two places around a distance. Bends are those between both ends of the track, in order.
    public static (HeightPoint From, HeightPoint To) Around(long start, long end, long lengthMm, ImmutableArray<HeightPoint> bends, long at)
    {
        // The first bend that does not lie before this place.
        int low = 0, high = bends.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (bends[middle].AtMm < at) low = middle + 1; else high = middle;
        }
        return (low > 0 ? bends[low - 1] : new(0, start), low < bends.Length ? bends[low] : new(lengthMm, end));
    }
}

public readonly record struct RailPose(double X, double Y, double Angle)
{
    public RailPose Offset(double lateral) =>
        new(X - Math.Sin(Angle) * lateral, Y + Math.Cos(Angle) * lateral, Angle);

    [System.Text.Json.Serialization.JsonIgnore]
    public RailPose Reversed => this with { Angle = Angle + Math.PI };
}

public readonly record struct RailSpan(RailPose Start, long LengthMm, double Curvature)
{
    public RailPose At(long mm)
    {
        if (mm < 0 || mm > LengthMm) throw new ArgumentOutOfRangeException(nameof(mm));
        return AtMetres(mm / 1000d);
    }

    // Goes on in the same way beyond both ends.
    public RailPose AtMetres(double length)
    {
        double half = length * Curvature / 2;
        double chord = half == 0 ? length : length * Math.Sin(half) / half;
        return new(Start.X + chord * Math.Cos(Start.Angle + half),
                   Start.Y + chord * Math.Sin(Start.Angle + half), Start.Angle + 2 * half);
    }

    // Project in the start frame. Always check both caps for points beyond a finite arc.
    public bool Within(double x, double y, double radius)
    {
        var end = At(LengthMm);
        if (double.Hypot(x - Start.X, y - Start.Y) <= radius ||
            double.Hypot(x - end.X, y - end.Y) <= radius) return true;
        var (sin, cos) = Math.SinCos(Start.Angle);
        double along = (x - Start.X) * cos + (y - Start.Y) * sin;
        double side = (y - Start.Y) * cos - (x - Start.X) * sin;
        if (Curvature == 0)
            return along >= 0 && along <= LengthMm / 1000d && Math.Abs(side) <= radius;
        double projected = Math.Atan2(along * Curvature, 1 - side * Curvature) / Curvature;
        double r = 1 / Curvature;
        return projected >= 0 && projected <= LengthMm / 1000d &&
               Math.Abs(double.Hypot(along, side - r) - Math.Abs(r)) <= radius;
    }

    // Whole millimetre on this span closest to a point.
    public long Nearest(double x, double y)
    {
        var (sin, cos) = Math.SinCos(Start.Angle);
        double along = (x - Start.X) * cos + (y - Start.Y) * sin;
        double side = (y - Start.Y) * cos - (x - Start.X) * sin;
        double projected = Curvature == 0 ? along : Math.Atan2(along * Curvature, 1 - side * Curvature) / Curvature;
        if (projected >= 0 && projected <= LengthMm / 1000d) return Math.Min(LengthMm, (long)Math.Round(projected * 1000));
        var end = At(LengthMm);
        return double.Hypot(x - Start.X, y - Start.Y) <= double.Hypot(x - end.X, y - end.Y) ? 0 : LengthMm;
    }
}

public sealed class RailPath
{
    // Metres and radians. Far more than rounding and far less than a millimetre.
    private const double Rounding = 1e-6;
    public ImmutableArray<RailSpan> Spans { get; }
    [System.Text.Json.Serialization.JsonIgnore]
    public long LengthMm { get; }

    [System.Text.Json.Serialization.JsonConstructor]
    public RailPath(ImmutableArray<RailSpan> spans)
        : this(spans.IsDefaultOrEmpty ? throw new ArgumentException("Empty path.") : spans[0].Start,
               spans.Select(s => (s.LengthMm, s.Curvature)).ToArray())
    {
        // Sines differ in the last digit between operating systems, so a save from another computer never matches exactly. The saved
        // places count, so that the world stays the same everywhere.
        if (!Spans.Zip(spans).All(p => Near(p.First.Start, p.Second.Start))) throw new ArgumentException("Disconnected alignment.");
        Spans = spans;

        static bool Near(RailPose a, RailPose b) => Math.Abs(a.X - b.X) <= Rounding && Math.Abs(a.Y - b.Y) <= Rounding && Math.Abs(a.Angle - b.Angle) <= Rounding;
    }

    public RailPath(RailPose start, params (long LengthMm, double Curvature)[] pieces)
    {
        if (pieces.Length == 0) throw new ArgumentException("Empty path.");
        if (!double.IsFinite(start.X) || !double.IsFinite(start.Y) || !double.IsFinite(start.Angle))
            throw new ArgumentException("Invalid path origin.");
        var spans = ImmutableArray.CreateBuilder<RailSpan>(pieces.Length);
        foreach (var (length, curvature) in pieces)
        {
            if (length <= 0 || !double.IsFinite(curvature) || Math.Abs(length / 1000d * curvature) > Math.PI)
                throw new ArgumentException("Provide positive lengths and turns of at most 180 degrees.");
            var span = new RailSpan(start, length, curvature);
            spans.Add(span);
            start = span.At(length);
            LengthMm = checked(LengthMm + length);
        }
        Spans = spans.MoveToImmutable();
    }

    public RailPose PointAt(long mm)
    {
        foreach (var span in Spans)
        {
            if (mm <= span.LengthMm) return span.At(mm);
            mm -= span.LengthMm;
        }
        throw new ArgumentOutOfRangeException(nameof(mm));
    }

    // Closest whole millimetre along the path and its distance from the point in metres.
    public (long Mm, double Distance) Nearest(double x, double y)
    {
        long before = 0;
        (long Mm, double Distance) best = (0, double.PositiveInfinity);
        foreach (var span in Spans)
        {
            long mm = span.Nearest(x, y);
            var p = span.At(mm);
            double distance = double.Hypot(p.X - x, p.Y - y);
            if (distance < best.Distance) best = (before + mm, distance);
            before += span.LengthMm;
        }
        return best;
    }

    public RailPath Reversed() => new(PointAt(LengthMm).Reversed,
        Spans.Reverse().Select(s => (s.LengthMm, -s.Curvature)).ToArray());

    // The line that keeps the same distance from this one, toward greater angles if positive. Straights stay straight and arcs keep
    // their centre. Null if a bend is too tight to have such a line on its inside.
    public RailPath? Beside(double offset)
    {
        var pieces = new List<(long, double)>();
        foreach (var span in Spans)
        {
            double share = 1 - span.Curvature * offset;
            if (share <= 0) return null;
            double curvature = span.Curvature / share;
            long mm = Math.Max(1, (long)Math.Round(span.LengthMm * share));
            // Rounding must not turn half a circle into more.
            if (Math.Abs(curvature) * mm / 1000 > Math.PI) mm--;
            if (mm == 0) return null;
            pieces.Add((mm, curvature));
        }
        return new(PointAt(0).Offset(offset), [.. pieces]);
    }

    // The same line between two distances.
    public RailPath Part(long from, long to)
    {
        if (from < 0 || from >= to || to > LengthMm) throw new ArgumentOutOfRangeException(nameof(from));
        var pieces = new List<(long, double)>();
        long before = 0;
        foreach (var span in Spans)
        {
            long length = Math.Min(to, before + span.LengthMm) - Math.Max(from, before);
            if (length > 0) pieces.Add((length, span.Curvature));
            before += span.LengthMm;
        }
        return new(PointAt(from), [.. pieces]);
    }

    public bool Within(double x, double y, double radius)
    {
        foreach (var span in Spans)
            if (span.Within(x, y, radius)) return true;
        return false;
    }
}

public static class PineCrossing
{
    public const int HalfWidth = 600, HalfHeight = 480, Margin = 4;
    public static readonly Window Bounds = new(-HalfWidth - Margin, -HalfHeight - Margin,
        HalfWidth + Margin, HalfHeight + Margin);

    private const double R = 72, Turn = 54 / R;
    public static readonly RailPath Line = new(
        new RailPose(-90 - R * Math.Sin(Turn), -R * (1 - Math.Cos(Turn)), 0),
        (90000, 0), (54000, 1 / R), (54000, -1 / R), (90000, 0));
}
