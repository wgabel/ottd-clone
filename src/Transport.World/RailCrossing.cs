namespace Transport.World;

// Finds the places where two lines cross. Lines that only touch, as tracks do where they join, do not cross.
public static class RailCrossing
{
    // Radians. Below this two lines are taken to run along each other.
    private const double Least = 0.03;
    // Metres. A bend this wide is almost straight, and its centre would be too far away to calculate with.
    private const double Flat = 100_000;

    // Distances along both lines in millimetres and the angle between them in radians, at most a right angle.
    public static List<(long First, long Second, double Angle)> Between(RailPath a, RailPath b)
    {
        var found = new List<(long First, long Second, double Angle)>();
        if (!Near(a, b)) return found;
        long before = 0;
        foreach (var p in a.Spans)
        {
            long past = 0;
            foreach (var q in b.Spans)
            {
                foreach (var (x, y) in Candidates(p, q))
                    if (Refine(p, q, x, y) is var (s, t, angle) && (First: before + s, Second: past + t) is var at &&
                        // Where two spans meet, both find the same place.
                        !found.Any(f => Math.Abs(f.First - at.First) < 10 && Math.Abs(f.Second - at.Second) < 10))
                        found.Add((at.First, at.Second, angle));
                past += q.LengthMm;
            }
            before += p.LengthMm;
        }
        found.Sort();
        return found;
    }

    // No point of a line is farther from its middle than half of its length.
    private static bool Near(RailPath a, RailPath b)
    {
        var (p, q) = (a.PointAt(a.LengthMm / 2), b.PointAt(b.LengthMm / 2));
        return double.Hypot(p.X - q.X, p.Y - q.Y) <= (a.LengthMm + b.LengthMm) / 2000d + 0.01;
    }

    private static IEnumerable<(double X, double Y)> Candidates(RailSpan p, RailSpan q)
    {
        bool straight = IsFlat(p), other = IsFlat(q);
        if (straight && other)
        {
            var (a, b) = (Chord(p), Chord(q));
            double cross = a.Dx * b.Dy - a.Dy * b.Dx;
            if (Math.Abs(cross) < 1e-9) yield break;
            double t = ((b.X - a.X) * b.Dy - (b.Y - a.Y) * b.Dx) / cross;
            yield return (a.X + t * a.Dx, a.Y + t * a.Dy);
        }
        else if (straight || other)
        {
            var (line, arc) = straight ? (Chord(p), Centre(q)) : (Chord(q), Centre(p));
            double along = (arc.X - line.X) * line.Dx + (arc.Y - line.Y) * line.Dy;
            double off = (arc.X - line.X) * line.Dy - (arc.Y - line.Y) * line.Dx, half = arc.R * arc.R - off * off;
            if (half <= 0) yield break;
            half = Math.Sqrt(half);
            foreach (double t in new[] { along - half, along + half }) yield return (line.X + t * line.Dx, line.Y + t * line.Dy);
        }
        else
        {
            var (a, b) = (Centre(p), Centre(q));
            double dx = b.X - a.X, dy = b.Y - a.Y, d = double.Hypot(dx, dy);
            if (d < 1e-9) yield break;
            double along = (d * d + a.R * a.R - b.R * b.R) / (2 * d), half = a.R * a.R - along * along;
            if (half <= 0) yield break;
            half = Math.Sqrt(half);
            foreach (double side in new[] { half, -half }) yield return (a.X + (along * dx - side * dy) / d, a.Y + (along * dy + side * dx) / d);
        }
    }

    private static bool IsFlat(RailSpan s) => Math.Abs(s.Curvature) * Flat < 1;
    private static (double X, double Y, double R) Centre(RailSpan s) => s.Start.Offset(1 / s.Curvature) is var c ? (c.X, c.Y, Math.Abs(1 / s.Curvature)) : default;
    private static (double X, double Y, double Dx, double Dy) Chord(RailSpan s)
    {
        var end = s.At(s.LengthMm);
        double dx = end.X - s.Start.X, dy = end.Y - s.Start.Y, length = double.Hypot(dx, dy);
        return (s.Start.X, s.Start.Y, dx / length, dy / length);
    }

    // Moves along both spans until their points meet. Null if that is beyond an end or if they hardly differ in direction there.
    private static (long S, long T, double Angle)? Refine(RailSpan p, RailSpan q, double x, double y)
    {
        double s = p.Nearest(x, y) / 1000d, t = q.Nearest(x, y) / 1000d;
        for (int i = 0; i < 8; i++)
        {
            var (a, b) = (p.AtMetres(s), q.AtMetres(t));
            var ((sinA, cosA), (sinB, cosB)) = (Math.SinCos(a.Angle), Math.SinCos(b.Angle));
            double cross = cosA * sinB - sinA * cosB, dx = b.X - a.X, dy = b.Y - a.Y;
            if (Math.Abs(cross) < Math.Sin(Least)) return null;
            if (double.Hypot(dx, dy) < 1e-6)
            {
                long first = (long)Math.Round(s * 1000), second = (long)Math.Round(t * 1000);
                return first < 0 || first > p.LengthMm || second < 0 || second > q.LengthMm ? null : (first, second, Math.Asin(Math.Min(1, Math.Abs(cross))));
            }
            s += (dx * sinB - dy * cosB) / cross;
            t += (dx * sinA - dy * cosA) / cross;
        }
        return null;
    }
}
