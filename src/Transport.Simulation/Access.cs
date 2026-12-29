using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Answers where track could lead in a new world, and finds the easiest place for a pass where it could not.
//
// It asks the land only every 40 m and looks at the average height of the land around each point, because track lies in cuttings
// and on banks. From the homestead it spreads out over all points that track can climb to. So one pass over the grid tells for
// the whole world what can be reached. It is an estimate: single tracks still have to be planned by the player.
internal sealed class Access
{
    private const int Step = 40, Corners = Step / Relief.Cell, Margin = 400;
    // The steepest way in a share of its length, which leaves room below the limit of track, and how far track may lie from the average height.
    private const double Steepest = 0.06, Digging = 5, Even = 2;
    // Passes climb less than that. No pass is cut or filled deeper than this many metres, or longer.
    private const double PassSlope = 0.05, Deepest = 35, Longest = 3000;
    private const int PassRadius = 14;
    // The points of the grid that belong to a pass are this close to it.
    private const double OnPass = 28;
    // A pass keeps this far from track and from the spots of other cells.
    private const int Apart = 200;
    // How many ends of a pass are tried, and the metres between them.
    private const int Ends = 30, Between = 150;
    private static readonly (int I, int J, double Metres)[] Ways =
        [(1, 0, Step), (0, 1, Step), (-1, 0, Step), (0, -1, Step), (1, 1, Step * 1.4142135623730951), (-1, 1, Step * 1.4142135623730951), (-1, -1, Step * 1.4142135623730951), (1, -1, Step * 1.4142135623730951)];

    private readonly int left, low, side;
    private readonly double[] heights, average;
    private readonly bool[] water, rock;
    // Points that can be reached.
    private bool[] reached;
    private Relief land;

    public Access(Relief land, int cx, int cy)
    {
        this.land = land;
        int half = Placement.Region / 2 + Margin;
        (left, low, side) = ((int)Math.Floor((cx - half) / (double)Step), (int)Math.Floor((cy - half) / (double)Step), 2 * half / Step + 2);
        (heights, average, water, rock, reached) = (new double[side * side], new double[side * side], new bool[side * side], new bool[side * side], new bool[side * side]);
        Survey(0, side - 1, 0, side - 1);
    }

    private double X(int at) => (left + at % side) * (double)Step;
    private double Y(int at) => (low + at / side) * (double)Step;

    private void Survey(int i0, int i1, int j0, int j1)
    {
        (i0, i1, j0, j1) = (Math.Max(0, i0), Math.Min(side - 1, i1), Math.Max(0, j0), Math.Min(side - 1, j1));
        // Every point is asked on its own, so the order does not matter.
        Parallel.For(j0, j1 + 1, j =>
        {
            for (int i = i0; i <= i1; i++)
            {
                int at = j * side + i;
                long ci = (left + i) * (long)Corners, cj = (low + j) * (long)Corners;
                heights[at] = land.Alone(ci, cj);
                water[at] = heights[at] == 0 && land.Water.At(X(at), Y(at)) > 0;
            }
        });
        Parallel.For(j0, j1 + 1, j =>
        {
            for (int i = i0; i <= i1; i++)
            {
                int at = j * side + i;
                double here = heights[at];
                // Low land that is even over many metres has no rock, so the land is not asked there. That saves most of the time.
                bool even = Math.Abs(here) < 10 && Math.Abs(here - heights[j * side + Math.Max(0, i - 1)]) < Even && Math.Abs(here - heights[j * side + Math.Min(side - 1, i + 1)]) < Even &&
                    Math.Abs(here - heights[Math.Max(0, j - 1) * side + i]) < Even && Math.Abs(here - heights[Math.Min(side - 1, j + 1) * side + i]) < Even;
                rock[at] = !even && land.Stony((left + i) * (long)Corners, (low + j) * (long)Corners);
            }
        });
        for (int j = Math.Max(0, j0 - 1); j <= Math.Min(side - 1, j1 + 1); j++)
            for (int i = Math.Max(0, i0 - 1); i <= Math.Min(side - 1, i1 + 1); i++)
            {
                double sum = 0;
                int count = 0;
                for (int b = Math.Max(0, j - 1); b <= Math.Min(side - 1, j + 1); b++)
                    for (int a = Math.Max(0, i - 1); a <= Math.Min(side - 1, i + 1); a++, count++) sum += heights[b * side + a];
                average[j * side + i] = sum / count;
            }
        // Track follows a pass, so the slopes beside it do not count there.
        foreach (var pass in land.Works.Where(w => w.Line.Length > 2))
            for (int j = Math.Max(j0 - 1, (int)Math.Floor(pass.Bottom / (double)Step) - low); j <= Math.Min(j1 + 1, (pass.Top / Step) - low); j++)
                for (int i = Math.Max(i0 - 1, (int)Math.Floor(pass.Left / (double)Step) - left); i <= Math.Min(i1 + 1, (pass.Right / Step) - left); i++)
                {
                    int at = j * side + i;
                    if (i < 0 || j < 0 || i >= side || j >= side || water[at] || pass.From(X(at), Y(at)) is not ( <= OnPass, var height)) continue;
                    (heights[at], average[at], rock[at]) = (height, height, false);
                }
    }

    // After a ground work.
    public void Notice(Relief land, Groundwork work)
    {
        this.land = land;
        Survey((int)Math.Floor(work.Left / (double)Step) - left, (int)Math.Ceiling(work.Right / (double)Step) - left, (int)Math.Floor(work.Bottom / (double)Step) - low, (int)Math.Ceiling(work.Top / (double)Step) - low);
    }

    // Land far above the plain would need a pass deeper than allowed, so the way rather leads around it.
    private static double High(double metres) => metres <= 0 ? 0 : metres / 5 + metres * metres / 40;
    private bool Solid(int at) => water[at] || rock[at];
    private bool Open(int at) => !Solid(at) && Math.Abs(heights[at] - average[at]) <= Digging;
    // The neighbour in one direction, or -1. Diagonal ways need land on both sides, so that they never slip between two rocks.
    private int Next(int at, int way, bool through)
    {
        var (i, j, _) = Ways[way];
        int a = at % side + i, b = at / side + j;
        if (a < 0 || b < 0 || a >= side || b >= side) return -1;
        return through || i == 0 || j == 0 || !Solid(b * side + at % side) && !Solid(at / side * side + a) ? b * side + a : -1;
    }

    // The cell of every point, for walls.
    private int[] owners = [];
    public void Divide(Cells cells)
    {
        owners = new int[side * side];
        Parallel.For(0, side, j => { for (int at = j * side; at < (j + 1) * side; at++) owners[at] = cells.At(X(at), Y(at)); });
    }

    // Spreads out from a place. Walls names cells that nobody can cross, once the grid is divided.
    public bool[] Spread(double x, double y, Func<int, bool>? walls = null)
    {
        var found = new bool[side * side];
        var queue = new Queue<int>();
        foreach (int at in Around(x, y, 60)) if (Open(at)) { found[at] = true; queue.Enqueue(at); }
        while (queue.TryDequeue(out int at))
            for (int way = 0; way < Ways.Length; way++)
                if (Next(at, way, false) is >= 0 and var next && !found[next] && Open(next) && Math.Abs(average[next] - average[at]) <= Steepest * Ways[way].Metres && walls?.Invoke(owners[next]) != true)
                {
                    found[next] = true;
                    queue.Enqueue(next);
                }
        return found;
    }

    public void SpreadFrom(double x, double y) => reached = Spread(x, y);
    public bool Reaches(double x, double y) => Reaches(reached, x, y);
    public bool Reaches(bool[] found, double x, double y) => Around(x, y, 60).Any(at => found[at]);

    private IEnumerable<int> Around(double x, double y, double radius)
    {
        for (int j = (int)Math.Ceiling((y - radius) / Step) - low; j <= (y + radius) / Step - low; j++)
            for (int i = (int)Math.Ceiling((x - radius) / Step) - left; i <= (x + radius) / Step - left; i++)
                if (i >= 0 && j >= 0 && i < side && j < side && double.Hypot(X(j * side + i) - x, Y(j * side + i) - y) <= radius) yield return j * side + i;
    }

    // The easiest pass from a yard to land that can be reached, or null if every one would be too deep. Ground is the level ground
    // around the yard, and the pass climbs only beyond it. Taken names what it keeps away from.
    public Groundwork? Pass(double x, double y, Groundwork ground, Func<double, double, bool> taken)
    {
        int from = Around(x, y, Step).Where(at => !water[at]).OrderBy(at => double.Hypot(X(at) - x, Y(at) - y)).FirstOrDefault(-1);
        if (from < 0) return null;
        var costs = new double[side * side];
        var before = new int[side * side];
        Array.Fill(costs, double.MaxValue);
        var queue = new PriorityQueue<int, double>();
        (costs[from], before[from]) = (0, -1);
        queue.Enqueue(from, 0);
        int tried = 0;
        var ends = new List<int>();
        while (queue.TryDequeue(out int at, out double cost))
        {
            if (cost > costs[at]) continue;
            // The first land that can be reached is often too close for a gentle climb, so the way can lead on from there.
            if (reached[at] && ends.All(e => double.Hypot(X(e) - X(at), Y(e) - Y(at)) >= Between))
            {
                ends.Add(at);
                if (Along(at, true) is { } pass || Along(at, false) is { } longer && (pass = longer) != null) return pass;
                if (++tried == Ends) return null;
            }
            for (int way = 0; way < Ways.Length; way++)
            {
                int next = Next(at, way, true);
                if (next < 0 || water[next]) continue;
                double metres = Ways[way].Metres, slope = Math.Abs(average[next] - average[at]) / metres;
                bool easy = Open(next) && slope <= Steepest;
                // Shores keep their land, so no pass can help there.
                if (!easy && (land.Water.At(X(next), Y(next)) > Relief.ShoreAt || taken(X(next), Y(next)) && double.Hypot(X(next) - x, Y(next) - y) > Apart)) continue;
                double sum = cost + metres * (easy ? 1 : 3 + (rock[next] ? 6 : 0) + 60 * Math.Max(0, slope - Steepest) + High(heights[next] - land.Plain(X(next), Y(next)) - 30));
                if (sum >= costs[next]) continue;
                (costs[next], before[next]) = (sum, at);
                queue.Enqueue(next, sum);
            }
        }
        return null;

        Groundwork? Along(int end, bool shorter)
        {
            var way = new List<int>();
            for (int at = end; at >= 0; at = before[at]) way.Add(at);
            way.Reverse();
            return Dig(way, shorter, x, y, ground);
        }
    }

    // A pass along a way over the grid. A shorter one leaves out the easy land at both ends.
    private Groundwork? Dig(List<int> way, bool shorter, double fromX, double fromY, Groundwork ground)
    {
        bool Easy(int n) => Open(way[n]) && Open(way[n + 1]) && Math.Abs(average[way[n + 1]] - average[way[n]]) <= Steepest * double.Hypot(X(way[n + 1]) - X(way[n]), Y(way[n + 1]) - Y(way[n]));
        int first = 0, last = way.Count - 1;
        while (shorter && first < last && Easy(first)) first++;
        while (shorter && last > first && Easy(last - 1)) last--;
        if (first == last) return null;
        (first, last) = (Math.Max(0, first - 1), Math.Min(way.Count - 1, last + 1));
        var points = way.GetRange(first, last - first + 1).Select(at => (X: X(at), Y: Y(at), Height: average[at])).ToArray();
        // It begins exactly where the yard is.
        if (first == 0) points[0] = (fromX, fromY, land.At(fromX, fromY).Height);
        // Rounds the corners of the grid.
        for (int round = 0; round < 6; round++)
        {
            var old = points.ToArray();
            for (int i = 1; i < points.Length - 1; i++) points[i] = ((old[i - 1].X + 2 * old[i].X + old[i + 1].X) / 4, (old[i - 1].Y + 2 * old[i].Y + old[i + 1].Y) / 4, old[i].Height);
        }
        var along = new double[points.Length];
        for (int i = 1; i < points.Length; i++) along[i] = along[i - 1] + double.Hypot(points[i].X - points[i - 1].X, points[i].Y - points[i - 1].Y);
        if (along[^1] > Longest) return null;
        // Both ends keep their heights, and so does everything on the ground of the yard.
        var kept = new List<int> { 0 };
        for (int i = 0; i < points.Length; i++)
        {
            var (away, level) = ground.From(points[i].X, points[i].Y);
            if (away > ground.Level) continue;
            points[i].Height = level;
            kept.Add(i);
        }
        kept.Add(points.Length - 1);
        foreach (int a in kept) foreach (int b in kept) if (Math.Abs(points[a].Height - points[b].Height) > PassSlope * Math.Abs(along[a] - along[b])) return null;
        // Half way between the highest line below the land and the lowest one above it that climb slowly enough.
        double most = 0;
        var line = ImmutableArray.CreateBuilder<GroundPoint>();
        for (int i = 0; i < points.Length; i++)
        {
            double below = double.MaxValue, above = double.MinValue;
            for (int k = 0; k < points.Length; k++)
            {
                double climb = PassSlope * Math.Abs(along[k] - along[i]);
                (below, above) = (Math.Min(below, points[k].Height + climb), Math.Max(above, points[k].Height - climb));
            }
            double height = (below + above) / 2;
            foreach (int k in kept) height = Math.Clamp(height, points[k].Height - PassSlope * Math.Abs(along[k] - along[i]), points[k].Height + PassSlope * Math.Abs(along[k] - along[i]));
            most = Math.Max(most, Math.Abs(height - land.At(points[i].X, points[i].Y).Height));
            line.Add(new((int)Math.Round(points[i].X), (int)Math.Round(points[i].Y), (int)Math.Round(height * 1000)));
        }
        return most > Deepest ? null : new(line.ToImmutable(), PassRadius, Groundwork.ReachFor(PassRadius, most));
    }
}
