using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Transport.World;

// What a new world does with a cell. Rim cells surround the region of the places. Nobody can build a place in wild ones.
public enum CellUse { Rim, Place, Empty, Wild }

// The middle of a cell and the spot in it where its place stands or can be built. Rim and wild cells have no spot of their own.
public readonly record struct Cell(int X, int Y, CellUse Use, int SpotX, int SpotY)
{
    [JsonIgnore] public bool Empty => Use == CellUse.Empty;
}

// Divides the land. Every point belongs to the cell whose middle is closest, so cells have straight sides and sharp corners.
// Only the middles are saved.
public sealed class Cells(ImmutableArray<Cell> all)
{
    public static readonly Cells None = new([]);
    // Cells at the rim of the world have no end of their own. Their outline ends this many metres from the middle.
    private const double Farthest = 4000;
    private readonly ImmutableArray<(double X, double Y)>?[] outlines = new ImmutableArray<(double X, double Y)>?[all.Length];

    public ImmutableArray<Cell> All => all;

    // The number of the cell at a place, or -1 in a world without cells. The first of several equally close ones counts.
    public int At(double x, double y)
    {
        var (found, best) = (-1, double.PositiveInfinity);
        for (int i = 0; i < all.Length; i++)
            if (Away(i, x, y) is var away && away < best) (found, best) = (i, away);
        return found;
    }

    public bool Holds(int cell, double x, double y) => At(x, y) == cell;
    private double Away(int cell, double x, double y) => (all[cell].X - x) * (all[cell].X - x) + (all[cell].Y - y) * (all[cell].Y - y);

    // Metres from a place to the closest side of its cell.
    public double Margin(double x, double y)
    {
        int cell = At(x, y);
        double least = double.MaxValue;
        for (int i = 0; i < all.Length; i++)
            if (i != cell) least = Math.Min(least, (Away(i, x, y) - Away(cell, x, y)) / (2 * double.Hypot(all[i].X - all[cell].X, all[i].Y - all[cell].Y)));
        return least;
    }

    // The corners of a cell in order.
    public ImmutableArray<(double X, double Y)> Outline(int cell)
    {
        if (outlines[cell] is { } known) return known;
        var (mx, my) = (all[cell].X, all[cell].Y);
        List<(double X, double Y)> corners = [(mx - Farthest, my - Farthest), (mx + Farthest, my - Farthest), (mx + Farthest, my + Farthest), (mx - Farthest, my + Farthest)];
        for (int other = 0; other < all.Length; other++)
        {
            if (other == cell) continue;
            var (nx, ny, far) = Between(cell, other);
            var left = new List<(double X, double Y)>();
            for (int i = 0; i < corners.Count; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % corners.Count]);
                double da = a.X * nx + a.Y * ny - far, db = b.X * nx + b.Y * ny - far;
                if (da <= 0) left.Add(a);
                if (da < 0 && db > 0 || da > 0 && db < 0) left.Add((a.X + (b.X - a.X) * da / (da - db), a.Y + (b.Y - a.Y) * da / (da - db)));
            }
            corners = left;
        }
        ImmutableArray<(double X, double Y)> made = [.. corners];
        outlines[cell] = made;
        return made;
    }

    // The line half way between two middles, as a direction of length 1 and how far the line lies along it.
    private (double X, double Y, double Far) Between(int cell, int other)
    {
        double dx = all[other].X - all[cell].X, dy = all[other].Y - all[cell].Y, length = double.Hypot(dx, dy);
        return (dx / length, dy / length, (dx * (all[cell].X + all[other].X) + dy * (all[cell].Y + all[other].Y)) / (2 * length));
    }

    // Stretches of a path inside a cell, in order. Works out where straights and arcs cross the sides, so length costs nothing.
    public IEnumerable<(long From, long To)> Within(int cell, RailPath path)
    {
        var outline = Outline(cell);
        if (outline.IsEmpty || !path.Within(all[cell].X, all[cell].Y, outline.Max(c => double.Hypot(c.X - all[cell].X, c.Y - all[cell].Y)))) yield break;
        var cuts = new SortedSet<long> { 0, path.LengthMm };
        long before = 0;
        foreach (var span in path.Spans)
        {
            for (int other = 0; other < all.Length; other++)
                if (other != cell)
                    foreach (double metres in Crossings(span, Between(cell, other)))
                        cuts.Add(before + Math.Clamp((long)Math.Round(metres * 1000), 0, span.LengthMm));
            before += span.LengthMm;
        }
        (long From, long To)? open = null;
        foreach (var (from, to) in cuts.Zip(cuts.Skip(1)))
        {
            var middle = path.PointAt((from + to) / 2);
            if (Holds(cell, middle.X, middle.Y)) open = (open?.From ?? from, to);
            else if (open is { } done) { yield return done; open = null; }
        }
        if (open is { } last) yield return last;
    }

    // Distances along a straight or an arc at which it crosses a line. An arc can do so twice.
    private static IEnumerable<double> Crossings(RailSpan span, (double X, double Y, double Far) line)
    {
        double length = span.LengthMm / 1000d, heading = span.Start.Angle - Math.Atan2(line.Y, line.X), missing = line.Far - span.Start.X * line.X - span.Start.Y * line.Y;
        if (span.Curvature == 0)
        {
            double at = missing / Math.Cos(heading);
            if (Math.Abs(Math.Cos(heading)) > 1e-9 && at > 0 && at < length) yield return at;
            yield break;
        }
        double sine = Math.Sin(heading) + span.Curvature * missing;
        if (Math.Abs(sine) > 1) yield break;
        foreach (double angle in new[] { Math.Asin(sine), Math.PI - Math.Asin(sine) })
        {
            double turn = (angle - heading) * Math.Sign(span.Curvature) % Math.Tau;
            if (turn < 0) turn += Math.Tau;
            if (turn / Math.Abs(span.Curvature) is var at && at < length) yield return at;
        }
    }
}
