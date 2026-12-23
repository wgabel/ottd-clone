using System.Collections.Immutable;

namespace Transport.World;

// Horizontal coordinates in metres, headings in radians. Positive curvature turns toward +Y.
public readonly record struct RailPose(double X, double Y, double Angle)
{
    public RailPose Offset(double lateral) =>
        new(X - Math.Sin(Angle) * lateral, Y + Math.Cos(Angle) * lateral, Angle);
}

public readonly record struct RailSpan(RailPose Start, long LengthMm, double Curvature)
{
    public RailPose At(long mm)
    {
        if (mm < 0 || mm > LengthMm) throw new ArgumentOutOfRangeException(nameof(mm));
        double length = mm / 1000d;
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
}

public sealed class RailPath
{
    public ImmutableArray<RailSpan> Spans { get; }
    [System.Text.Json.Serialization.JsonIgnore]
    public long LengthMm { get; }

    [System.Text.Json.Serialization.JsonConstructor]
    public RailPath(ImmutableArray<RailSpan> spans)
        : this(spans.IsDefaultOrEmpty ? throw new ArgumentException("Empty path.") : spans[0].Start,
               spans.Select(s => (s.LengthMm, s.Curvature)).ToArray())
    {
        if (!Spans.SequenceEqual(spans)) throw new ArgumentException("Disconnected alignment.");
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
