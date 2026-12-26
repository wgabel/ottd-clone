namespace Transport.World;

// Finds simple track between two points. A pose fixes the direction of travel there.
// Every function returns null when no such track exists. Callers judge radius and clearance.
public static class RailCurve
{
    // Lengths are whole millimetres, so a far end can miss its target by rounding.
    public const double JoinTolerance = 0.01;

    public static RailPath? Straight(double x, double y, double toX, double toY)
    {
        long mm = (long)Math.Round(1000 * double.Hypot(toX - x, toY - y));
        return mm == 0 ? null : new(new(x, y, Math.Atan2(toY - y, toX - x)), (mm, 0));
    }

    // One arc or straight that leaves along the start pose.
    public static RailPath? From(RailPose start, double x, double y) =>
        Arc(start, x, y) is { } piece ? new(start, piece) : null;

    // One piece if it fits both directions, otherwise two arcs that meet smoothly.
    public static RailPath? Between(RailPose start, RailPose end)
    {
        if (From(start, end.X, end.Y) is { } single && Meets(single.PointAt(single.LengthMm), end)) return single;

        // Both arcs get tangents of equal length d, which gives one solution for any pair of poses.
        double vx = end.X - start.X, vy = end.Y - start.Y;
        var (sin1, cos1) = Math.SinCos(start.Angle);
        var (sin2, cos2) = Math.SinCos(end.Angle);
        double along = vx * (cos1 + cos2) + vy * (sin1 + sin2);
        double bend = 2 * (1 - cos1 * cos2 - sin1 * sin2), square = vx * vx + vy * vy;
        double d = bend < 1e-9 ? square / (2 * along) : (-along + Math.Sqrt(along * along + bend * square)) / bend;
        if (!double.IsFinite(d) || d <= 0) return null;
        double x = (start.X + end.X + d * (cos1 - cos2)) / 2, y = (start.Y + end.Y + d * (sin1 - sin2)) / 2;
        if (Arc(start, x, y) is not { } first) return null;
        var middle = new RailSpan(start, first.LengthMm, first.Curvature).At(first.LengthMm);
        if (Arc(middle, end.X, end.Y) is not { } second) return null;
        var path = new RailPath(start, first, second);
        return Meets(path.PointAt(path.LengthMm), end) ? path : null;
    }

    // Sections of a bend that is no circle.
    private const int BendSections = 6;

    // A right angle whose tangents are as long as given. It is a quarter of an ellipse, and with equal tangents of a
    // circle. Arcs follow the ellipse, each through the points and directions of its ends, so the bend grows or fades evenly.
    public static RailPath? Bend(RailPose start, RailPose end, double first, double second)
    {
        if (Math.Abs(first - second) < 0.001) return Between(start, end);
        double side = Math.Sin(end.Angle - start.Angle) < 0 ? -1 : 1;
        var (sin, cos) = Math.SinCos(start.Angle);
        var pieces = new List<(long, double)>();
        var at = start;
        for (int i = 1; i <= BendSections; i++)
        {
            double turned = Math.PI / 2 * i / BendSections, u = Math.Atan2(first * Math.Sin(turned), second * Math.Cos(turned));
            double along = first * Math.Sin(u), aside = side * second * (1 - Math.Cos(u));
            var goal = i == BendSections ? end : new(start.X + along * cos - aside * sin, start.Y + along * sin + aside * cos, start.Angle + side * turned);
            if (Between(at, goal) is not { } part) return null;
            foreach (var span in part.Spans) pieces.Add((span.LengthMm, span.Curvature));
            at = part.PointAt(part.LengthMm);
        }
        var path = new RailPath(start, [.. pieces]);
        return Meets(path.PointAt(path.LengthMm), end) ? path : null;
    }

    public static bool Meets(RailPose a, RailPose b) =>
        double.Hypot(a.X - b.X, a.Y - b.Y) < JoinTolerance && Math.Cos(a.Angle - b.Angle) > 1 - 1e-6;

    private static (long LengthMm, double Curvature)? Arc(RailPose start, double x, double y)
    {
        double dx = x - start.X, dy = y - start.Y, chord = double.Hypot(dx, dy);
        if (chord < 0.001) return null;
        // The chord bisects the initial and final tangent angles.
        double turn = 2 * Math.IEEERemainder(Math.Atan2(dy, dx) - start.Angle, Math.Tau);
        if (Math.Abs(turn) > Math.PI) return null;
        double curvature = 2 * Math.Sin(turn / 2) / chord;
        if (Math.Abs(curvature) < 1e-9) curvature = 0;
        long mm = Math.Max(1, (long)Math.Round(1000 * (curvature == 0 ? chord : turn / curvature)));
        if (Math.Abs(curvature) * mm / 1000 > Math.PI) mm--;
        return (mm, curvature);
    }
}
