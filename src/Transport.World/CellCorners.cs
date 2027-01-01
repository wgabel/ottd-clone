using System.Collections.Concurrent;

namespace Transport.World;

// Lines from every corner of a Worley cell to the point in its middle. The value is how far the nearest line of the cell is, in widths of a cell. Two
// cells mirror each other at their border, so the value has no step there. tools/noise-lab/index.html has the same formula.
internal sealed class CellCorners(uint key)
{
    // A point lies at least a tenth of a cell from the border of its square. Three squares away is as far as another point can touch a cell.
    private const int Reach = 3, Most = 100_000;
    private static readonly (int A, int B)[] around = [.. Enumerable.Range(-Reach, 2 * Reach + 1)
        .SelectMany(b => Enumerable.Range(-Reach, 2 * Reach + 1).Select(a => (A: a, B: b))).Where(c => c != (0, 0)).OrderBy(c => c.A * c.A + c.B * c.B)];
    private static readonly (int A, int B)[] near = [(0, 0), .. around.Where(c => Math.Abs(c.A) < Reach && Math.Abs(c.B) < Reach)];

    // The corners of every cell that somebody asked for, seen from its point.
    private readonly ConcurrentDictionary<(double I, double J), (double X, double Y)[]> cells = new();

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
        if (!cells.TryGetValue(cell, out var corners))
        {
            if (cells.Count > Most) cells.Clear();
            cells[cell] = corners = Corners(cell.I, cell.J);
        }
        foreach (var c in corners)
        {
            double t = Math.Clamp((atX * c.X + atY * c.Y) / (c.X * c.X + c.Y * c.Y), 0, 1), dx = atX - c.X * t, dy = atY - c.Y * t;
            least = Math.Min(least, dx * dx + dy * dy);
        }
        return Math.Sqrt(least);
    }

    // Cuts a large square with the line halfway to every other point. What is left is the cell.
    private (double X, double Y)[] Corners(double i, double j)
    {
        var own = Point(i, j);
        List<(double X, double Y)> shape = [(-4, -4), (4, -4), (4, 4), (-4, 4)], cut = [];
        foreach (var (a, b) in around)
        {
            var other = Point(i + a, j + b);
            double x = a + other.X - own.X, y = b + other.Y - own.Y, half = (x * x + y * y) / 2;
            cut.Clear();
            for (int k = 0; k < shape.Count; k++)
            {
                var (from, to) = (shape[k], shape[(k + 1) % shape.Count]);
                double f = from.X * x + from.Y * y - half, t = to.X * x + to.Y * y - half;
                if (f <= 0) cut.Add(from);
                if (f < 0 && t > 0 || f > 0 && t < 0) cut.Add((from.X + (to.X - from.X) * f / (f - t), from.Y + (to.Y - from.Y) * f / (f - t)));
            }
            (shape, cut) = (cut, shape);
        }
        return [.. shape];
    }
}
