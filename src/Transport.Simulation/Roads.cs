using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Lays the roads of the old world, once when a world is created. They have nothing to do with the railway: neither knows
// about the other and roads block nothing.
//
// The shortest set of links joins all places that last, and a few more links make loops. Each link takes the easiest way over
// the squares of a grid. Existing road is cheaper, so roads merge and part at junctions. In the end the ways between junctions
// become straights and arcs. Every step keeps to the same limits, so the result never has to be repaired.
public static class Roads
{
    public static ImmutableArray<Road> Lay(uint seed, Relief land, RailScenario rules, ImmutableArray<ActorState> actors)
    {
        if (actors.IsEmpty) return [];
        var paths = new RoadPlan(land, rules, actors).Paths();
        return Wear(seed, paths);
    }

    // The share of all sections that cannot be seen at first, how many sections lie between two random numbers, and how much
    // single sections differ from their neighbours.
    private const double Invisible = 0.25, Single = 0.2;
    private const int Stretch = 5;

    // Chance and the ruin of the land count the same. The worst quarter of all sections in the world is gone and the best one is like new.
    private static ImmutableArray<Road> Wear(uint seed, List<RailPath> paths)
    {
        var all = new List<(int Path, int Section, double Worn)>();
        for (int i = 0; i < paths.Count; i++)
        {
            var random = new Dice(seed, 0x20AD, i);
            double Next() => random.Below(1000) / 1000d;
            double from = Next(), to = Next();
            for (int n = 0; n < Road.SectionsOf(paths[i]); n++)
            {
                if (n > 0 && n % Stretch == 0) (from, to) = (to, Next());
                var p = paths[i].PointAt(Math.Min(paths[i].LengthMm, (n * 2 + 1) * Road.Section * 500L));
                all.Add((i, n, from + (to - from) * (n % Stretch) / Stretch + Single * Next() + WorldMaps.Ruin.At(seed, p.X, p.Y)));
            }
        }
        var conditions = paths.Select(p => new int[Road.SectionsOf(p)]).ToArray();
        int rank = 0;
        foreach (var (path, section, _) in all.OrderByDescending(s => s.Worn).ThenBy(s => s.Path).ThenBy(s => s.Section))
        {
            double share = (rank++ + 1d) / all.Count;
            conditions[path][section] = share <= Invisible ? 0 : Math.Max(1, (int)Math.Round(100 * (share - Invisible) / (1 - Invisible)));
        }
        return [.. paths.Select((p, i) => new Road(p, [.. conditions[i]]))];
    }
}

// Finds the ways of all roads of one world and forgets everything else.
internal sealed class RoadPlan
{
    private readonly record struct Spot(double X, double Y)
    {
        public double To(Spot other) => double.Hypot(other.X - X, other.Y - Y);
    }
    // Where a road can leave the dirt track of a place. It first goes on straight from Start to Out and then to a corner of the grid.
    private readonly record struct Gate(int Place, Spot Start, Spot Out, int Cell, double Cost);

    // Metres between the corners of the grid, and how far it reaches beyond the outermost places.
    private const int Cell = 20, Margin = 600;
    // Bends begin this far before a corner at least, which is half of the shortest line.
    private const double Tangent = Cell / 2d;
    // The land is asked this often along a road, in metres.
    private const double Often = 5;
    // Roads stay this far from the middle of any place, where its buildings and dirt tracks are.
    private const double Middle = DirtTracks.End - 8;
    // What a metre up or down costs in metres on the level, what a metre on existing road costs, and how many links are added for loops.
    private const double Climb = 10, Reuse = 0.6;
    private const int Loops = 3;
    // A search that takes more steps than this gives up. Otherwise the search for a way that does not exist would look at the whole world.
    private const int Patience = 120_000;
    // The widest bend, the least angle between two roads at a junction, and how much more a straight line may cost than the way it replaces.
    private const double WidestRadius = 200, LeastFork = Math.PI / 15, Straighter = 1.02;

    private static readonly (int I, int J, double Metres)[] Ways =
        [.. from i in Enumerable.Range(-2, 5) from j in Enumerable.Range(-2, 5) where (i, j) != (0, 0) && (Math.Max(Math.Abs(i), Math.Abs(j)) == 1 || Math.Abs(i * j) == 2)
            orderby Math.Atan2(j, i) select (i, j, Math.Sqrt(i * i + j * j) * Cell)];
    private static readonly int Count = Ways.Length;

    private readonly Relief land;
    private readonly RailScenario rules;
    private readonly Spot[] middles;
    private readonly int places, left, bottom, wide, high;
    private readonly List<Gate> gates = [];
    private readonly ILookup<int, Gate> gatesAt;
    // Of each corner how easy it is to build there, or 0 if nothing leads across, and its height.
    private readonly float[] ease, heights;
    // Of each step whether a road can follow it, which is checked when somebody asks, and whether one lies there.
    private readonly bool?[] free;
    private readonly bool[] laid;
    // Roads near each corner, and all lines of roads from node to node.
    private readonly Dictionary<int, List<(Spot, Spot)>> close = [];
    private readonly Dictionary<Spot, int> numbers = [];
    private readonly List<Spot> nodes = [];
    private readonly List<List<int>> links = [];
    // Nodes where a road leaves the direction of a dirt track.
    private readonly HashSet<int> outs = [];

    public RoadPlan(Relief land, RailScenario rules, ImmutableArray<ActorState> actors)
    {
        (this.land, this.rules) = (land, rules);
        middles = [.. actors.Select(a => new Spot(a.X, a.Y))];
        left = (int)Math.Floor((middles.Min(m => m.X) - Margin) / Cell);
        bottom = (int)Math.Floor((middles.Min(m => m.Y) - Margin) / Cell);
        wide = (int)Math.Ceiling((middles.Max(m => m.X) + Margin) / Cell) - left + 1;
        high = (int)Math.Ceiling((middles.Max(m => m.Y) + Margin) / Cell) - bottom + 1;
        (ease, heights) = (new float[wide * high], new float[wide * high]);
        (free, laid) = (new bool?[wide * high * Count], new bool[wide * high * Count]);
        Survey();

        // Scrap piles and wrecks run out, so no road was ever built to them.
        var lasting = actors.Where(a => Industry.RecipeOf(a.Kind).Lasts).ToArray();
        places = lasting.Length;
        for (int i = 0; i < places; i++)
            foreach (var end in DirtTracks.Ends(lasting[i].Kind.ToString(), lasting[i].Id, lasting[i].X, lasting[i].Y)) AddGates(i, end);
        gatesAt = gates.ToLookup(g => g.Cell);
    }

    private void AddGates(int place, RailPose end)
    {
        Spot start = new(end.X, end.Y), at = new(Math.Round(end.X + Cell * Math.Cos(end.Angle), 3), Math.Round(end.Y + Cell * Math.Sin(end.Angle), 3));
        if (double.IsInfinity(Cost(start, at))) return;
        int i = (int)Math.Round(at.X / Cell) - left, j = (int)Math.Round(at.Y / Cell) - bottom;
        for (int b = Math.Max(0, j - 2); b <= Math.Min(high - 1, j + 2); b++)
            for (int a = Math.Max(0, i - 2); a <= Math.Min(wide - 1, i + 2); a++)
            {
                int cell = b * wide + a;
                if (at.To(On(cell)) < Cell || ease[cell] == 0 || !Bends(start, at, On(cell))) continue;
                double cost = Cost(at, On(cell));
                if (!double.IsInfinity(cost)) gates.Add(new(place, start, at, cell, cost));
            }
    }

    private Spot On(int cell) => new((cell % wide + left) * (double)Cell, (cell / wide + bottom) * (double)Cell);
    private int Next(int cell, int way)
    {
        int i = cell % wide + Ways[way].I, j = cell / wide + Ways[way].J;
        return i < 0 || i >= wide || j < 0 || j >= high ? -1 : j * wide + i;
    }

    // The land --------------------------------------------------------------------------------------------------------

    private bool Open(double x, double y) => Allowed(x, y) && land.At(x, y).Usable;

    // On the map and away from the middle of every place.
    private bool Allowed(double x, double y)
    {
        if (rules.Width is { } w && Math.Abs(x) > w / 2d || rules.Height is { } h && Math.Abs(y) > h / 2d) return false;
        foreach (var m in middles) if ((m.X - x) * (m.X - x) + (m.Y - y) * (m.Y - y) < Middle * Middle) return false;
        return true;
    }

    // Asks the land once about every corner. That takes most of the time, so all threads of the processor help. Each fills its own
    // corners and none depends on another. The land remembers what lies close together, so they work on compact blocks.
    private void Survey()
    {
        const int block = 16;
        int columns = (wide + block - 1) / block, rows = (high + block - 1) / block;
        Parallel.For(0, columns * rows, n =>
        {
            int i0 = n % columns * block, j0 = n / columns * block;
            for (int j = j0; j < Math.Min(high, j0 + block); j++)
                for (int i = i0; i < Math.Min(wide, i0 + block); i++)
                {
                    int cell = j * wide + i;
                    var (x, y) = On(cell);
                    if (!Allowed(x, y)) continue;
                    ease[cell] = (float)land.Buildable(x, y);
                    heights[cell] = (float)land.At(x, y).Height;
                }
        });
    }

    // What it costs to follow a line, or infinity if it is too steep or touches rock, water or the middle of a place anywhere.
    private double Cost(RailSpan span)
    {
        double metres = span.LengthMm / 1000d, sum = 0, before = 0;
        int count = Math.Max(1, (int)Math.Ceiling(metres / Often));
        for (int k = 0; k <= count; k++)
        {
            var p = span.At(span.LengthMm * k / count);
            RailPose a = p.Offset(Road.Width / 2d), b = p.Offset(-Road.Width / 2d);
            if (!Open(p.X, p.Y) || !Open(a.X, a.Y) || !Open(b.X, b.Y)) return double.PositiveInfinity;
            double height = land.At(p.X, p.Y).Height;
            if (k > 0)
            {
                double up = Math.Abs(height - before), part = metres / count;
                if (up * 100 > Road.MaxClimb * part) return double.PositiveInfinity;
                int i = (int)Math.Round(p.X / Cell) - left, j = (int)Math.Round(p.Y / Cell) - bottom;
                // A road can pass closely beside rock although the nearest corner of the grid lies on it.
                double easy = i < 0 || i >= wide || j < 0 || j >= high ? 0 : ease[j * wide + i];
                sum += part / Math.Max(easy, 0.1) + Climb * up;
            }
            before = height;
        }
        return sum;
    }
    private double Cost(Spot a, Spot b) => Cost(new RailSpan(new(a.X, a.Y, Math.Atan2(b.Y - a.Y, b.X - a.X)), (long)Math.Round(a.To(b) * 1000), 0));

    // What a step to a neighbour costs: its length, more where building is hard, and the difference in height. Infinity if it is too steep.
    private double Step(int cell, int way, int next)
    {
        double up = Math.Abs(heights[next] - heights[cell]), metres = Ways[way].Metres;
        if (ease[next] == 0 || up * 100 > Road.MaxClimb * metres) return double.PositiveInfinity;
        return (metres * (1 / ease[cell] + 1 / ease[next]) / 2 + Climb * up) * (laid[cell * Count + way] ? Reuse : 1);
    }
    private bool Free(int cell, int way, int next) => free[cell * Count + way] ??= !double.IsInfinity(Cost(On(cell), On(next)));

    private static double Turn(Spot a, Spot b, Spot c) => Math.IEEERemainder(Math.Atan2(c.Y - b.Y, c.X - b.X) - Math.Atan2(b.Y - a.Y, b.X - a.X), Math.Tau);
    private const double NoTurn = 1e-6;

    // The arc that rounds a corner. It begins and ends so many metres from it. Null if it would be too tight.
    private static RailSpan? Arc(Spot a, Spot b, Spot c, double tangent)
    {
        double turn = Turn(a, b, c), radius = tangent / Math.Tan(Math.Abs(turn) / 2);
        if (radius < Road.MinRadius) return null;
        double angle = Math.Atan2(b.Y - a.Y, b.X - a.X);
        long mm = Math.Max(1, (long)Math.Round(1000 * radius * Math.Abs(turn)));
        return new(new(b.X - tangent * Math.Cos(angle), b.Y - tangent * Math.Sin(angle), angle), mm, turn * 1000 / mm);
    }

    // Whether a road can go round a corner between any two lines of the shortest length.
    private bool Bends(Spot a, Spot b, Spot c) => Math.Abs(Turn(a, b, c)) < NoTurn || Arc(a, b, c, Tangent) is { } arc && !double.IsInfinity(Cost(arc));

    // Whether two lines meet anywhere but at a common end, or leave a common end almost in the same direction.
    private static bool Cross(Spot a, Spot b, Spot c, Spot d)
    {
        if (a == c || a == d) return Fork(a, b, a == c ? d : c);
        if (b == c || b == d) return Fork(b, a, b == c ? d : c);
        static double Side(Spot p, Spot q, Spot r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        return Math.Max(a.X, b.X) >= Math.Min(c.X, d.X) && Math.Max(c.X, d.X) >= Math.Min(a.X, b.X) && Math.Max(a.Y, b.Y) >= Math.Min(c.Y, d.Y) && Math.Max(c.Y, d.Y) >= Math.Min(a.Y, b.Y) &&
            Side(a, b, c) * Side(a, b, d) <= 0 && Side(c, d, a) * Side(c, d, b) <= 0;
        static bool Fork(Spot at, Spot p, Spot q) =>
            p != q && Math.Abs(Math.IEEERemainder(Math.Atan2(p.Y - at.Y, p.X - at.X) - Math.Atan2(q.Y - at.Y, q.X - at.X), Math.Tau)) < LeastFork;
    }

    // Links -----------------------------------------------------------------------------------------------------------

    public List<RailPath> Paths()
    {
        var pairs = Pairs();
        // The shortest set of links that joins everything. A link that turns out to be impossible gives way to the next one.
        var group = Enumerable.Range(0, places).ToArray();
        var far = new double[places, places];
        for (int a = 0; a < places; a++) for (int b = 0; b < places; b++) far[a, b] = a == b ? 0 : double.PositiveInfinity;
        var rest = new List<(double Cost, int A, int B)>();
        foreach (var pair in pairs)
        {
            if (group[pair.A] == group[pair.B]) { rest.Add(pair); continue; }
            if (Find(pair.A, pair.B) is not { } way) continue;
            Lay(way);
            Join(pair);
            int old = group[pair.B];
            for (int i = 0; i < places; i++) if (group[i] == old) group[i] = group[pair.A];
        }
        // Loops go where they save the longest way round. A link that would mostly use existing road is no loop.
        for (int loops = 0; loops < Loops && rest.Count > 0;)
        {
            var pair = rest.MaxBy(p => far[p.A, p.B] / p.Cost);
            rest.Remove(pair);
            if (Find(pair.A, pair.B) is not { } way) continue;
            double whole = 0, fresh = 0;
            for (int i = 1; i < way.Count; i++)
            {
                whole += way[i - 1].To(way[i]);
                if (!Joined(way[i - 1], way[i])) fresh += way[i - 1].To(way[i]);
            }
            if (fresh < whole / 2) continue;
            Lay(way);
            Join(pair);
            loops++;
        }
        return Shapes();

        void Join((double Cost, int A, int B) pair)
        {
            for (int a = 0; a < places; a++)
                for (int b = 0; b < places; b++)
                    far[a, b] = Math.Min(far[a, b], Math.Min(far[a, pair.A] + pair.Cost + far[pair.B, b], far[a, pair.B] + pair.Cost + far[pair.A, b]));
        }
    }

    // Neighbouring places with about what a road between them costs, the cheapest first. All places spread over the land at once
    // until they meet, which finds every link that the shortest set can need. Corners and the land between two corners are not checked yet.
    private List<(double Cost, int A, int B)> Pairs()
    {
        var costs = new double[wide * high];
        Array.Fill(costs, double.PositiveInfinity);
        var owner = new int[wide * high];
        var queue = new PriorityQueue<int, (double, int)>();
        foreach (var g in gates)
            if (g.Cost < costs[g.Cell])
            {
                (costs[g.Cell], owner[g.Cell]) = (g.Cost, g.Place);
                queue.Enqueue(g.Cell, (g.Cost, g.Cell));
            }
        var best = new Dictionary<(int A, int B), double>();
        while (queue.TryDequeue(out int cell, out var at))
        {
            if (at.Item1 > costs[cell]) continue;
            for (int way = 0; way < Count; way++)
            {
                int next = Next(cell, way);
                if (next < 0) continue;
                double sum = at.Item1 + Step(cell, way, next);
                if (double.IsInfinity(sum)) continue;
                if (sum < costs[next])
                {
                    (costs[next], owner[next]) = (sum, owner[cell]);
                    queue.Enqueue(next, (sum, next));
                }
                else if (owner[next] != owner[cell])
                {
                    var pair = (Math.Min(owner[cell], owner[next]), Math.Max(owner[cell], owner[next]));
                    double whole = sum + costs[next];
                    if (!best.TryGetValue(pair, out double known) || whole < known) best[pair] = whole;
                }
            }
        }
        return [.. best.Select(p => (Cost: p.Value, p.Key.A, p.Key.B)).OrderBy(p => p.Cost).ThenBy(p => p.A).ThenBy(p => p.B)];
    }

    // The easiest way between two places, or null if none was found. A road remembers where it came from, because it can only turn so far.
    private List<Spot>? Find(int from, int to)
    {
        var (left, most) = Left(from, to);
        var costs = new Dictionary<int, double>();
        // The state before this one, or below 0 the gate.
        var came = new Dictionary<int, int>();
        var queue = new PriorityQueue<(int State, double Cost), (double, int)>();
        for (int g = 0; g < gates.Count; g++)
            if (gates[g].Place == from && Pays(gates[g]) is var cost && !double.IsInfinity(cost))
                Reach(Facing(gates[g].Out, On(gates[g].Cell)) + gates[g].Cell * Count, cost, -g - 1);
        (double Cost, int State, Gate Gate)? end = null;
        int steps = 0;
        while (queue.TryDequeue(out var item, out var order))
        {
            if (end is { } found && order.Item1 >= found.Cost) break;
            if (++steps > Patience) return null;
            var (state, cost) = item;
            if (cost > costs[state]) continue;
            int cell = state / Count;
            var here = On(cell);
            var before = Before(state);
            foreach (var g in gatesAt[cell])
                if (g.Place == to && cost + Pays(g) is var whole && whole < (end?.Cost ?? double.PositiveInfinity) && Bends(before, here, g.Out)) end = (whole, state, g);
            for (int way = 0; way < Count; way++)
            {
                int next = Next(cell, way), reached = next * Count + way;
                double sum = next < 0 ? double.PositiveInfinity : cost + Step(cell, way, next);
                if (double.IsInfinity(sum) || costs.TryGetValue(reached, out double known) && known <= sum || !Free(cell, way, next)) continue;
                var there = On(next);
                if (!Bends(before, here, there) || !laid[cell * Count + way] && Crossed(cell, here, there)) continue;
                Reach(reached, sum, state);
            }
        }
        if (end is not { } last) return null;
        var points = new List<Spot> { last.Gate.Start, last.Gate.Out };
        int at = last.State;
        for (; at >= 0; at = came[at]) points.Add(On(at / Count));
        points.Add(gates[-at - 1].Out);
        points.Add(gates[-at - 1].Start);
        points.Reverse();
        return points;

        Spot Before(int state) => came[state] is >= 0 and var s ? On(s / Count) : gates[-came[state] - 1].Out;
        double Pays(Gate g) => Joined(g.Out, On(g.Cell)) ? g.Cost * Reuse : Crossed(g.Cell, On(g.Cell), g.Out) ? double.PositiveInfinity : g.Cost;
        void Reach(int state, double cost, int origin)
        {
            if (costs.TryGetValue(state, out double known) && known <= cost) return;
            (costs[state], came[state]) = (cost, origin);
            queue.Enqueue((state, cost), (cost + Math.Min(left[state / Count], most), state));
        }
    }

    // What is left from each corner to a place if roads could turn at will, so never too much. It guides the search above. Corners
    // that are farther than the place where the road begins only know that they are at least that far.
    private (double[] Costs, double Most) Left(int from, int to)
    {
        var costs = new double[wide * high];
        Array.Fill(costs, double.PositiveInfinity);
        var queue = new PriorityQueue<int, (double, int)>();
        void Reach(int cell, double cost)
        {
            if (cost >= costs[cell]) return;
            costs[cell] = cost;
            queue.Enqueue(cell, (cost, cell));
        }
        foreach (var g in gates) if (g.Place == to) Reach(g.Cell, g.Cost * Reuse);
        var goals = gates.Where(g => g.Place == from).Select(g => g.Cell).ToHashSet();
        double most = 0;
        while (goals.Count > 0 && queue.TryDequeue(out int cell, out var at))
        {
            if (at.Item1 > costs[cell]) continue;
            most = at.Item1;
            goals.Remove(cell);
            for (int way = 0; way < Count; way++) if (Next(cell, way) is >= 0 and var next) Reach(next, most + Step(cell, way, next));
        }
        return (costs, most);
    }

    private static int Facing(Spot from, Spot to)
    {
        double angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
        return Enumerable.Range(0, Count).MinBy(w => Math.Abs(Math.IEEERemainder(Math.Atan2(Ways[w].J, Ways[w].I) - angle, Math.Tau)));
    }

    // Roads meet only at corners of the grid, so that every meeting is a junction.
    private bool Crossed(int cell, Spot a, Spot b)
    {
        if (!close.TryGetValue(cell, out var near)) return false;
        foreach (var (c, d) in near) if (Cross(a, b, c, d)) return true;
        return false;
    }

    private bool Joined(Spot a, Spot b) => numbers.TryGetValue(a, out int i) && numbers.TryGetValue(b, out int j) && links[i].Contains(j);

    private void Lay(List<Spot> way)
    {
        outs.Add(Number(way[1]));
        outs.Add(Number(way[^2]));
        for (int n = 1; n < way.Count; n++)
        {
            var (a, b) = (way[n - 1], way[n]);
            if (Joined(a, b)) continue;
            links[Number(a)].Add(Number(b));
            links[Number(b)].Add(Number(a));
            // Every step that could cross this line starts at most two corners away from it.
            for (int j = At(Math.Min(a.Y, b.Y), bottom, high) - 2; j <= At(Math.Max(a.Y, b.Y), bottom, high) + 3; j++)
                for (int i = At(Math.Min(a.X, b.X), left, wide) - 2; i <= At(Math.Max(a.X, b.X), left, wide) + 3; i++)
                {
                    if (i < 0 || i >= wide || j < 0 || j >= high) continue;
                    if (!close.TryGetValue(j * wide + i, out var near)) close[j * wide + i] = near = [];
                    near.Add((a, b));
                }
            // The first and last two points of a way belong to its places. All others are corners of the grid.
            if (n < 3 || n > way.Count - 3) continue;
            var (p, q) = (At(a.Y, bottom, high) * wide + At(a.X, left, wide), At(b.Y, bottom, high) * wide + At(b.X, left, wide));
            laid[p * Count + Facing(a, b)] = laid[q * Count + Facing(b, a)] = true;
        }
        static int At(double metres, int first, int size) => Math.Clamp((int)Math.Floor(metres / Cell) - first, 0, size - 1);
        int Number(Spot at)
        {
            if (numbers.TryGetValue(at, out int known)) return known;
            nodes.Add(at);
            links.Add([]);
            return numbers[at] = nodes.Count - 1;
        }
    }

    // Shapes ----------------------------------------------------------------------------------------------------------

    private List<RailPath> Shapes()
    {
        // Lines from one junction or place to the next.
        var lines = new List<List<Spot>>();
        var done = new HashSet<(int, int)>();
        for (int n = 0; n < nodes.Count; n++)
        {
            if (links[n].Count == 2) continue;
            foreach (int first in links[n])
            {
                if (!done.Add((n, first))) continue;
                var line = new List<Spot> { nodes[n] };
                int before = n, at = first;
                while (links[at].Count == 2)
                {
                    line.Add(nodes[at]);
                    (before, at) = (at, links[at][0] == before ? links[at][1] : links[at][0]);
                }
                line.Add(nodes[at]);
                done.Add((at, before));
                lines.Add(line);
            }
        }
        for (int i = 0; i < lines.Count; i++) while (Straighten(lines, i)) { }
        return [.. lines.Select((_, i) => Shape(lines, i))];
    }

    // How many corners one straight line can replace.
    private const int Farthest = 60;

    // Replaces corners by straight lines where that costs hardly more and all limits are kept. Says whether it found any.
    private bool Straighten(List<List<Spot>> lines, int number)
    {
        var line = lines[number];
        bool changed = false;
        for (int i = 0; i < line.Count - 2; i++)
        {
            double most = 0;
            int last = i;
            // Roads go on straight from a dirt track, so that corner stays.
            while (last < line.Count - 1 && last - i < Farthest && (last == i || !outs.Contains(numbers[line[last]]))) last++;
            for (int j = i; j < last; j++) most += Cost(line[j], line[j + 1]);
            for (int j = last; j > i + 1; most -= Cost(line[j - 1], line[j]), j--)
            {
                if (line[i].To(line[j]) < Cell || i > 0 && !Bends(line[i - 1], line[i], line[j]) || j < line.Count - 1 && !Bends(line[i], line[j], line[j + 1])) continue;
                if (Cost(line[i], line[j]) > most * Straighter || Meets(lines, number, i, j, line[i], line[j])) continue;
                line.RemoveRange(i + 1, j - i - 1);
                changed = true;
                break;
            }
        }
        return changed;
    }

    // Whether a new line between two corners of a road would meet any other line, except those of this road that it replaces.
    private static bool Meets(List<List<Spot>> lines, int number, int from, int to, Spot a, Spot b)
    {
        for (int n = 0; n < lines.Count; n++)
            for (int k = 0; k + 1 < lines[n].Count; k++)
                if (!(n == number && k >= from && k < to) && Cross(a, b, lines[n][k], lines[n][k + 1])) return true;
        return false;
    }

    private RailPath Shape(List<List<Spot>> lines, int number)
    {
        var line = lines[number];
        var pieces = new List<(long, double)>();
        double used = 0;
        for (int i = 1; i < line.Count; i++)
        {
            double length = line[i - 1].To(line[i]), tangent = 0;
            RailSpan? arc = null;
            if (i < line.Count - 1 && Math.Abs(Turn(line[i - 1], line[i], line[i + 1])) is >= NoTurn and var turn)
            {
                // The widest bend that fits. The narrowest one always does.
                tangent = Math.Min(Math.Min(length, line[i].To(line[i + 1])) / 2, WidestRadius * Math.Tan(turn / 2));
                while (tangent > Tangent && !Fits(tangent)) tangent /= 2;
                tangent = Math.Max(tangent, Tangent);
                arc = Arc(line[i - 1], line[i], line[i + 1], tangent);
            }
            long mm = (long)Math.Round((length - used - tangent) * 1000);
            if (mm > 0) pieces.Add((mm, 0));
            if (arc is { } bend) pieces.Add((bend.LengthMm, bend.Curvature));
            used = tangent;

            bool Fits(double far)
            {
                if (Arc(line[i - 1], line[i], line[i + 1], far) is not { } span || double.IsInfinity(Cost(span))) return false;
                const int chords = 6;
                for (int k = 0; k < chords; k++)
                {
                    RailPose a = span.At(span.LengthMm * k / chords), b = span.At(span.LengthMm * (k + 1) / chords);
                    if (Meets(lines, number, i - 1, i + 1, new(a.X, a.Y), new(b.X, b.Y))) return false;
                }
                return true;
            }
        }
        return new(new(line[0].X, line[0].Y, Math.Atan2(line[1].Y - line[0].Y, line[1].X - line[0].X)), [.. pieces]);
    }
}
