using System.Collections.Concurrent;

namespace Transport.World;

// Lines inside Worley cells, either from every corner to the point in the middle, or from the middle of every side straight inward. The value is how
// far the nearest line is, in widths of a cell, and with fade up to a tenth more towards its inner end. Sides have twice the distance, because cell
// edges grow as fast, and with fade up to 0.3 more, slowly at first. tools/noise-lab/index.html has the same formula.
internal sealed class CellLines(uint key, bool sides, double fade, double reach)
{
    // Three squares away is as far as another point can touch a cell.
    private const int Reach = 3, Most = 100_000;
    private static readonly (int A, int B)[] around = [.. Enumerable.Range(-Reach, 2 * Reach + 1)
        .SelectMany(b => Enumerable.Range(-Reach, 2 * Reach + 1).Select(a => (A: a, B: b))).OrderBy(c => c.A * c.A + c.B * c.B)];
    private static readonly (int A, int B)[] near = [.. around.Where(c => Math.Abs(c.A) < Reach && Math.Abs(c.B) < Reach)];

    // Another point: how many squares away it is, and where it is seen from the first one.
    private readonly record struct Neighbor(int A, int B, double X, double Y);

    // A corner of a cell seen from its point, and the neighbor behind the side that follows it.
    private readonly record struct Corner(double X, double Y, Neighbor Side);

    // A line: its inner end, the way from there to the border, and the square of its length.
    private readonly record struct Line(double X, double Y, double AlongX, double AlongY, double Square);

    // What was worked out for the cells that somebody asked for.
    private readonly ConcurrentDictionary<(double I, double J), Corner[]> shapes = new();
    private readonly ConcurrentDictionary<(double I, double J), Line[]> lines = new();

    private (double X, double Y) Point(double i, double j)
    {
        uint own = NoiseGraph.Corner(key, i, j);
        return (0.1 + 0.8 * (own & 0xffff) / 65535, 0.1 + 0.8 * (own >> 16) / 65535);
    }

    public double At(double x, double y)
    {
        double i = Math.Floor(x), j = Math.Floor(y), u = x - i, v = y - j, least = 99, atX = 0, atY = 0;
        var cell = (I: i, J: j);
        foreach (var (a, b) in near)
        {
            double besideX = Math.Max(0, Math.Max(a + 0.1 - u, u - a - 0.9)), besideY = Math.Max(0, Math.Max(b + 0.1 - v, v - b - 0.9));
            if (besideX * besideX + besideY * besideY > least) continue;
            var point = Point(i + a, j + b);
            double dx = u - a - point.X, dy = v - b - point.Y, far = dx * dx + dy * dy;
            if (far < least) (least, atX, atY, cell) = (far, dx, dy, (i + a, j + b));
        }
        double best = 99;
        foreach (var l in Kept(lines, cell, Beside))
        {
            double a = atX - l.X, b = atY - l.Y, t = l.Square > 0 ? Math.Clamp((a * l.AlongX + b * l.AlongY) / l.Square, 0, 1) : 1;
            double dx = a - l.AlongX * t, dy = b - l.AlongY * t;
            double far = Math.Sqrt(dx * dx + dy * dy);
            best = Math.Min(best, sides ? 2 * far + 0.3 * fade * (1 - t) * (1 - t) : far + 0.1 * fade * (1 - t));
        }
        return best;
    }

    private static T[] Kept<T>(ConcurrentDictionary<(double I, double J), T[]> all, (double I, double J) cell, Func<(double I, double J), T[]> make)
    {
        if (all.TryGetValue(cell, out var known)) return known;
        if (all.Count > Most) all.Clear();
        return all[cell] = make(cell);
    }

    // The lines of a cell and those of its neighbors, because one of them can be the nearest too.
    private Line[] Beside((double I, double J) cell) =>
    [
        .. Inner(cell),
        .. Kept(shapes, cell, Shape).SelectMany(c => Inner((cell.I + c.Side.A, cell.J + c.Side.B))
            .Select(l => l with { X = l.X + c.Side.X, Y = l.Y + c.Side.Y }))
    ];

    private IEnumerable<Line> Inner((double I, double J) cell)
    {
        var shape = Kept(shapes, cell, Shape);
        for (int k = 0; k < shape.Length; k++)
        {
            var c = shape[k];
            if (!sides)
            {
                yield return new(0, 0, c.X, c.Y, c.X * c.X + c.Y * c.Y);
                continue;
            }
            var next = shape[(k + 1) % shape.Length];
            double x = c.Side.X, y = c.Side.Y, middleX = (c.X + next.X) / 2, middleY = (c.Y + next.Y) / 2, t = 0.5 * reach;
            // It ends at its share of the way to beside the point, or where it would leave the cell.
            foreach (var (_, _, other) in shape)
            {
                double go = x * other.X + y * other.Y;
                if (go < 0) t = Math.Min(t, ((other.X * other.X + other.Y * other.Y) / 2 - middleX * other.X - middleY * other.Y) / -go);
            }
            yield return new(middleX - x * t, middleY - y * t, x * t, y * t, (x * t) * (x * t) + (y * t) * (y * t));
        }
    }

    // Cuts a large square with the line halfway to every other point. What is left is the cell.
    private Corner[] Shape((double I, double J) cell)
    {
        var own = Point(cell.I, cell.J);
        List<Corner> shape = [new(-4, -4, default), new(4, -4, default), new(4, 4, default), new(-4, 4, default)], cut = [];
        foreach (var (a, b) in around)
        {
            if (a == 0 && b == 0) continue;
            var point = Point(cell.I + a, cell.J + b);
            var other = new Neighbor(a, b, a + point.X - own.X, b + point.Y - own.Y);
            double half = (other.X * other.X + other.Y * other.Y) / 2;
            cut.Clear();
            for (int k = 0; k < shape.Count; k++)
            {
                var (from, to) = (shape[k], shape[(k + 1) % shape.Count]);
                double f = from.X * other.X + from.Y * other.Y - half, t = to.X * other.X + to.Y * other.Y - half;
                if (f <= 0) cut.Add(from);
                if (f < 0 && t > 0 || f > 0 && t < 0)
                    cut.Add(new(from.X + (to.X - from.X) * f / (f - t), from.Y + (to.Y - from.Y) * f / (f - t), f < 0 ? other : from.Side));
            }
            (shape, cut) = (cut, shape);
        }
        return [.. shape];
    }
}
