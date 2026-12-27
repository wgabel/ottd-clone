namespace Transport.World;

// The ground of one place, such as a mine or a city. A freight yard trades with the place if its middle stands on it, and clients
// paint exactly this shape. It is a formula of the seed and the natural land and is never saved.
//
// It is all land that is close enough to the middle. A metre up or down counts as much as ten on the level, and some ground is
// harder to cross than other ground. Nothing leads across rock or water, so the ground bends around them.
public sealed class PlaceGround
{
    // Metres that the ground reaches on ordinary level land, and that it never exceeds. Places stand more than twice as far apart.
    public const int Usual = 200, Farthest = 260;
    // Costs are known at the corners of a square grid.
    public const int Cell = 10, Half = Farthest / Cell, Side = 2 * Half + 1;
    // How many metres on the level one metre of height counts for, and how hard easy and difficult ground is to cross.
    private const double Climb = 10, Easy = 0.78, Hard = 1.6;
    // The value of land that is too far away.
    private const float Outside = -0.25f;

    // Steps to a neighbour in sixteen directions, so that level ground comes out round.
    private static readonly (int I, int J, double Metres)[] Ways =
        [.. from i in Enumerable.Range(-2, 5) from j in Enumerable.Range(-2, 5) where (i, j) != (0, 0) && (Math.Max(Math.Abs(i), Math.Abs(j)) == 1 || Math.Abs(i * j) == 2)
            select (i, j, Math.Sqrt(i * i + j * j) * Cell)];

    private readonly float[] values = new float[Side * Side];
    public int X { get; }
    public int Y { get; }
    // Row by row: 1 in the middle, 0 at the border and negative outside.
    public ReadOnlySpan<float> Values => values;

    public PlaceGround(uint seed, Relief land, int x, int y)
    {
        (X, Y) = (x, y);
        var points = new (bool Known, bool Usable, double Height, double Hard)[Side * Side];
        var costs = new double[Side * Side];
        Array.Fill(costs, double.MaxValue);
        Array.Fill(values, Outside);
        const double most = Usual * (1 - Outside);
        var queue = new PriorityQueue<int, double>();
        int middle = Half * Side + Half;
        costs[middle] = 0;
        queue.Enqueue(middle, 0);
        while (queue.TryDequeue(out int at, out double cost))
        {
            if (cost > costs[at]) continue;
            values[at] = (float)(1 - cost / Usual);
            var here = Point(at);
            foreach (var (i, j, metres) in Ways)
            {
                int column = at % Side + i, row = at / Side + j;
                if (column is < 0 or >= Side || row is < 0 or >= Side) continue;
                int next = row * Side + column;
                var there = Point(next);
                if (!there.Usable) continue;
                double sum = cost + metres * (here.Hard + there.Hard) / 2 + Climb * Math.Abs(there.Height - here.Height);
                if (sum >= most || sum >= costs[next]) continue;
                costs[next] = sum;
                queue.Enqueue(next, sum);
            }
        }

        (bool Known, bool Usable, double Height, double Hard) Point(int at)
        {
            if (points[at].Known) return points[at];
            double px = X + (at % Side - Half) * Cell, py = Y + (at / Side - Half) * Cell;
            var here = land.At(px, py);
            return points[at] = (true, here.Usable, here.Height, Easy + (Hard - Easy) * WorldMaps.Footing.At(seed, px, py));
        }
    }

    // Evenly between the corners of the grid. Clients draw the border from the same numbers.
    public double At(double x, double y)
    {
        double u = (x - X) / Cell + Half, v = (y - Y) / Cell + Half;
        if (!(u >= 0 && v >= 0 && u < Side - 1 && v < Side - 1)) return Outside;
        int i = (int)u, j = (int)v, at = j * Side + i;
        (u, v) = (u - i, v - j);
        return (values[at] * (1 - u) + values[at + 1] * u) * (1 - v) + (values[at + Side] * (1 - u) + values[at + Side + 1] * u) * v;
    }

    public bool Holds(double x, double y) => At(x, y) > 0;

    // The border as short lines, two for a square of the grid at most.
    public IEnumerable<((double X, double Y) From, (double X, double Y) To)> Border()
    {
        for (int j = 0; j < Side - 1; j++)
            for (int i = 0; i < Side - 1; i++)
            {
                (int I, int J)[] corners = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)];
                var crossings = new List<(double, double)>(4);
                for (int k = 0; k < 4; k++)
                {
                    var (a, b) = (corners[k], corners[(k + 1) % 4]);
                    double from = values[a.J * Side + a.I], to = values[b.J * Side + b.I];
                    if (from > 0 == to > 0) continue;
                    double t = from / (from - to);
                    crossings.Add((X + (a.I + (b.I - a.I) * t - Half) * Cell, Y + (a.J + (b.J - a.J) * t - Half) * Cell));
                }
                for (int k = 0; k + 1 < crossings.Count; k += 2) yield return (crossings[k], crossings[k + 1]);
            }
    }
}
