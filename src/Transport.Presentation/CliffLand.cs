using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// The rocks that stand along the walls of ravines, in the order of the parts in Cliffs.cs.
public enum CliffPart { Wide1, Wide2, Wide3, Broken, Narrow1, Narrow2, Rubble1, Rubble2 }

// One rock. Along is the direction of the wall, and the rock faces its right side, seen from above with Y down. Height is that of its
// foot. Broad and High are sizes, and Tint from 0 to 1 how light it is.
public readonly record struct CliffRock(CliffPart Part, double X, double Y, double Height, double AlongX, double AlongY, double Broad, double High, double Tint);

// Walls of ravines as they look: one steep drop from the edge to the foot, with rocks side by side in front of it. The rules never read
// it. The share of a place says how far down the wall it lies, from 0 at the edge to 1 on the floor.
// Only one thread may use an instance.
public sealed class CliffLand(Relief land, ImmutableArray<BuiltTrack> built)
{
    private const int Cell = Relief.Cell;
    // The drop lies around Edge and ends at Foot. A gentle slope leads from there to the land of the rules at Out.
    private const double Edge = 0.07, Half = 0.045, Foot = 0.84, Out = 0.9;
    // Ravines less deep than this keep the land of the rules.
    private const double Shallow = 8, Deep = 16;
    // Metres from track and from land that the player shaped. Up to Bare the land is that of the rules, and from Clear on nothing changes.
    public const double Bare = 14, Clear = 40;
    // How high the parts are, and how far each one reaches along the wall. Its slabs go a little farther and hide the seams.
    private const double Tall = 28;
    private static readonly double[] wide = [18, 18, 18, 14, 9.5, 7];

    private readonly Dictionary<(int, int), double> falls = [], lows = [], depths = [], shares = [];

    private static double Kept(Dictionary<(int, int), double> known, int i, int j, Func<int, int, double> make) =>
        known.TryGetValue((i, j), out double v) ? v : known[(i, j)] = make(i, j);
    private static double Mix(double x, double y, int size, Func<int, int, double> at)
    {
        double a = Math.Floor(x / size), b = Math.Floor(y / size), u = x / size - a, v = y / size - b;
        var (i, j) = ((int)a, (int)b);
        return (at(i, j) * (1 - u) + at(i + 1, j) * u) * (1 - v) + (at(i, j + 1) * (1 - u) + at(i + 1, j + 1) * u) * v;
    }

    // How many metres the ravine lies below the land at a corner.
    private double Fall(int i, int j) => Kept(falls, i, j, (i, j) => land.Fall(i * (double)Cell, j * (double)Cell));
    // The same for every place on a wall: the deepest floor close by, evened out. Every second corner has a number.
    private double Low(int i, int j) => Kept(lows, i, j, (i, j) =>
    {
        double most = 0;
        for (int b = -4; b <= 4; b++) for (int a = -4; a <= 4; a++) if (a * a + b * b <= 17) most = Math.Max(most, Fall((i + a) * 2, (j + b) * 2));
        return most;
    });
    public double Depth(double x, double y) => Mix(x, y, 2 * Cell, (i, j) => Kept(depths, i, j, (i, j) =>
    {
        double sum = 0;
        for (int b = -2; b <= 2; b++) for (int a = -2; a <= 2; a++) sum += Low(i + a, j + b);
        return sum / 25;
    }));
    private double Share(int i, int j) => Kept(shares, i, j, (i, j) =>
    {
        double sum = 0;
        for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++) sum += Fall(i + a, j + b) * (2 - Math.Abs(a)) * (2 - Math.Abs(b));
        return sum == 0 ? 0 : sum / 16 / Math.Max(1, Depth(i * (double)Cell, j * (double)Cell));
    });
    private double Share(double x, double y) => Mix(x, y, Cell, Share);
    // The land without the ravine.
    private double Filled(double x, double y) => Mix(x, y, Cell, (i, j) => land.CornerMm(i, j) / 1000d + Fall(i, j));

    private static double Step(double from, double to, double v)
    {
        double t = Math.Clamp((v - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    // From 0 where track or shaped land is close to 1.
    private double Room(double x, double y)
    {
        double away = land.MovedAway(x, y, Clear);
        foreach (var track in built) if (track.Path.Within(x, y, away)) away = Math.Min(away, track.Path.Nearest(x, y).Distance);
        return Step(Bare, Clear, away);
    }

    // How much a place belongs to a cliff, from 0 to 1.
    public double Much(double x, double y)
    {
        double share = Share(x, y);
        if (share is <= 0 or >= Out) return 0;
        double much = Math.Min(1, share / 0.02) * (1 - Step(Out - 0.1, Out, share)) * Step(Shallow, Deep, Depth(x, y));
        return much == 0 ? 0 : much * Room(x, y);
    }

    // Whether a square of the land has any cliff. Both squares at a side give the same answer about that side.
    public bool Crosses(int x, int y)
    {
        double a = Share(x / Cell, y / Cell), b = Share(x / Cell + 1, y / Cell), c = Share(x / Cell, y / Cell + 1), d = Share(x / Cell + 1, y / Cell + 1);
        return Math.Max(Math.Max(a, b), Math.Max(c, d)) > 0 && Math.Min(Math.Min(a, b), Math.Min(c, d)) < Out;
    }

    // Usual is the height of the rules.
    public double Height(double x, double y, double usual)
    {
        double much = Much(x, y);
        if (much == 0) return usual;
        double share = Share(x, y), down = share < Edge - Half ? 0 : share < Edge + Half ? Foot * (share - Edge + Half) / (2 * Half) : Foot + (Out - Foot) * Math.Min(1, (share - Edge - Half) / (Out - Edge - Half));
        return usual + (Filled(x, y) - down * Depth(x, y) - usual) * much;
    }

    // All rocks whose piece of the edge lies in a window. Its sides must lie on corners of the land. The edge ends at the same places on
    // both sides of a border, and rocks fill each piece exactly, so windows fit together in any order.
    public IEnumerable<CliffRock> Rocks(Window w)
    {
        if (!land.Torn((w.Left + w.Right) / 2d, (w.Bottom + w.Top) / 2d, (w.Right - w.Left) * 0.7072)) return [];
        var rocks = new List<CliffRock>();
        foreach (var line in Edges(w)) Stand(rocks, line);
        return rocks;
    }

    // Lines along the edge. The floor is on their right side, seen from above with Y down.
    private List<(double X, double Y)[]> Edges(Window w)
    {
        // Every line crosses two sides of a square. A side is named by its corner and direction.
        var next = new Dictionary<(int, int, bool), (int, int, bool)>();
        for (int j = w.Bottom / Cell; j < w.Top / Cell; j++)
        for (int i = w.Left / Cell; i < w.Right / Cell; i++)
        {
            bool a = Share(i, j) > Edge, b = Share(i + 1, j) > Edge, c = Share(i + 1, j + 1) > Edge, d = Share(i, j + 1) > Edge;
            if (a == b && b == c && c == d) continue;
            // The corners in turn. A line goes from where the floor ends to where it begins next.
            (bool From, bool To, (int, int, bool) Side)[] sides = [(a, b, (i, j, true)), (b, c, (i + 1, j, false)), (c, d, (i, j + 1, true)), (d, a, (i, j, false))];
            for (int k = 0; k < 4; k++)
            {
                if (!sides[k].From || sides[k].To) continue;
                int m = k;
                do m = (m + 1) % 4; while (sides[m].From || !sides[m].To);
                next[sides[k].Side] = sides[m].Side;
            }
        }
        (double, double) At((int I, int J, bool Across) side)
        {
            double a = Share(side.I, side.J), b = side.Across ? Share(side.I + 1, side.J) : Share(side.I, side.J + 1), t = (Edge - a) / (b - a);
            return side.Across ? ((side.I + t) * Cell, side.J * (double)Cell) : (side.I * (double)Cell, (side.J + t) * Cell);
        }
        var lines = new List<(double, double)[]>();
        // First the lines from border to border, then rings.
        var ends = next.Values.ToHashSet();
        foreach (var start in next.Keys.OrderBy(s => ends.Contains(s)).ThenBy(s => s).ToArray())
        {
            var line = new List<(double, double)>();
            var side = start;
            while (next.Remove(side, out var after)) { line.Add(At(side)); side = after; }
            if (line.Count == 0) continue;
            line.Add(At(side));
            lines.Add([.. line]);
        }
        return lines;
    }

    private void Stand(List<CliffRock> rocks, (double X, double Y)[] raw)
    {
        // Small bends disappear, so that rocks stand in calm fronts. Both ends stay where they are.
        var line = raw.Select((p, i) =>
        {
            int near = Math.Min(2, Math.Min(i, raw.Length - 1 - i));
            var part = raw[(i - near)..(i + near + 1)];
            return (X: part.Average(q => q.X), Y: part.Average(q => q.Y));
        }).ToArray();
        var far = new double[line.Length];
        for (int i = 1; i < far.Length; i++) far[i] = far[i - 1] + Math.Sqrt(Math.Pow(line[i].X - line[i - 1].X, 2) + Math.Pow(line[i].Y - line[i - 1].Y, 2));
        double length = far[^1];
        if (length < 0.5) return;
        (double X, double Y) At(double d)
        {
            int i = Array.BinarySearch(far, d);
            if (i < 0) i = ~i;
            if (i <= 0) return line[0];
            if (i >= far.Length) return line[^1];
            double t = (d - far[i - 1]) / Math.Max(1e-6, far[i] - far[i - 1]);
            return (line[i - 1].X + (line[i].X - line[i - 1].X) * t, line[i - 1].Y + (line[i].Y - line[i - 1].Y) * t);
        }
        double Turn(double d)
        {
            var (a, b, c) = (At(d - 9), At(d), At(d + 9));
            return d < 9 || d > length - 9 ? 0 : Math.IEEERemainder(Math.Atan2(c.Y - b.Y, c.X - b.X) - Math.Atan2(b.Y - a.Y, b.X - a.X), 2 * Math.PI);
        }
        var luck = new Random(HashCode(raw[0]));
        // Parts until the line is full. Then all become a little wider or narrower, so that they fill it exactly.
        var chosen = new List<(CliffPart Part, double Size, double Broad, double Wide)>();
        double sum = 0;
        while (sum < length)
        {
            var (x, y) = At(sum);
            double size = Math.Max(0.35, (Foot + 0.02) * Depth(x, y) / Tall * (0.96 + 0.09 * luck.NextDouble())), broad = Math.Clamp(size * 0.9, 0.7, 1.25);
            // Narrow parts go around corners and fill what is left at the end.
            bool narrow = length - sum < 12 || Enumerable.Range(0, 5).Any(k => Math.Abs(Turn(sum + 2 + 3 * k)) > 0.55);
            CliffPart part;
            do part = narrow ? luck.Next(3) == 0 ? CliffPart.Narrow1 : CliffPart.Narrow2 : luck.NextDouble() switch { < 0.24 => CliffPart.Wide1, < 0.48 => CliffPart.Wide2, < 0.7 => CliffPart.Wide3, < 0.8 => CliffPart.Broken, < 0.9 => CliffPart.Narrow1, _ => CliffPart.Narrow2 };
            while (!narrow && chosen.Count > 0 && chosen[^1].Part == part);
            double reach = wide[(int)part] * broad * 0.93;
            // Less than half a part is better shared by the others.
            if (chosen.Count > 0 && length - sum < reach / 2) break;
            chosen.Add((part, size, broad, reach));
            sum += reach;
        }
        double fit = length / sum, d = 0;
        foreach (var (part, size, usual, reach) in chosen)
        {
            var (from, middle, to) = (At(d), At(d + reach * fit / 2), At(d + reach * fit));
            d += reach * fit;
            double ax = to.X - from.X, ay = to.Y - from.Y, across = Math.Sqrt(ax * ax + ay * ay), tint = luck.NextDouble(), ahead = 0.2 + luck.NextDouble() * 1.6, stones = luck.NextDouble(), out_ = 9 + luck.NextDouble() * 9;
            if (across < 0.3) continue;
            (ax, ay) = (ax / across, ay / across);
            double x = (from.X + to.X + 2 * middle.X) / 4, y = (from.Y + to.Y + 2 * middle.Y) / 4, deep = Depth(x, y), top = Filled(x, y);
            // Where the drawn wall is lower, because of track, shaped land or a shallow end, no rock stands.
            if (Step(Shallow, Deep, deep) * Math.Min(Room(x, y), Room(x - ay * 10, y + ax * 10)) < 0.75) continue;
            rocks.Add(new(part, x - ay * ahead, y + ax * ahead, top + 0.01 * deep - size * Tall - 0.6, ax, ay, usual * Math.Max(0.5, fit), size, tint));
            if (stones >= 0.42 || deep < 24) continue;
            var (sx, sy) = (middle.X - ay * out_, middle.Y + ax * out_);
            rocks.Add(new(stones < 0.21 ? CliffPart.Rubble1 : CliffPart.Rubble2, sx, sy, Height(sx, sy, land.At(sx, sy).Height) - 0.4, ax, ay, 0.8 + 0.4 * tint, 0.9, tint));
        }
    }

    // The same on every machine.
    private static int HashCode((double X, double Y) p) => unchecked((int)Math.Floor(p.X * 16) * 73856093 ^ (int)Math.Floor(p.Y * 16) * 19349663) & int.MaxValue;
}
