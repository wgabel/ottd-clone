using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Divides a new world into cells and finds a spot in each where a place can stand, with room for a freight yard and a way there.
//
// The homestead comes first, on land that needs little work. Then every other cell gets a spot. Where the land has
// none, the easiest place is made level, and where no track could reach it, a pass is made. Each cell is worked on only once, so
// this always ends. A cell that cannot be helped becomes wild land. The places then spread out over the spots, and each takes
// the one that suits it best, see Siting.cs.
internal sealed class Layout
{
    // Metres. The least distance between two middles, how much farther chance can move them apart, and the cells around the region.
    private const int Least = 800, Spread = 700, Rim = 900, RimStep = 1000, Middles = 3000;
    // Spots keep this far from the sides of their cell and from passes to other cells, and the grounds of two places never meet.
    private const int Edge = 100, Apart = 2 * PlaceGround.Farthest, PassAway = 260;
    private const int Tries = 60;
    // Middle of a yard as seen from the middle of its place, in metres, and how uneven the land below it may be.
    private static readonly int[] YardAway = [115, 135];
    private const double YardUneven = 2;
    // The radius of level ground below a place and the one that also holds a yard, and how far land is moved at most for it.
    // Spots above High are taken only if there is no other, and none lies above Highest.
    private const int PlaceRadius = 45, WideRadius = 48;
    private const double Deepest = 25, High = 45, Highest = 70;

    private readonly RailScenario rules;
    private readonly Relief wild;
    private readonly uint seed;
    private readonly int cx, cy, attempt;
    private Cells cells;
    private readonly Dictionary<int, (int X, int Y, int YardX, int YardY)> spots = [];
    private readonly List<Groundwork> works = [];
    public Relief Land { get; private set; }
    // The cell of the homestead.
    private int home = -1;

    private Layout(RailScenario rules, uint seed, Relief wild, int attempt)
    {
        (this.rules, this.seed, this.wild, this.attempt, Land) = (rules, seed, wild, attempt, wild);
        var random = new Dice(seed, 0xCE11, attempt);
        int half = Placement.Region / 2, away = attempt / 10 * 250;
        // The region moves away from the origin if mountains, lakes or craters cover the land there.
        (cx, cy) = away == 0 ? (0, 0) : (random.Below(2 * away) - away, random.Below(2 * away) - away);
        var all = new List<Cell>();
        bool Inside(int x, int y) => (rules.Width is not { } w || Math.Abs(x) + PlaceGround.Usual <= w / 2) && (rules.Height is not { } h || Math.Abs(y) + PlaceGround.Usual <= h / 2);
        for (int tries = 0; tries < Middles; tries++)
        {
            int x = cx + random.Below(Placement.Region / 10) * 10 - half, y = cy + random.Below(Placement.Region / 10) * 10 - half, apart = Least + random.Below(Spread + 1);
            if (Inside(x, y) && all.All(c => double.Hypot(c.X - x, c.Y - y) >= apart)) all.Add(new(x, y, CellUse.Wild, x, y));
        }
        // Cells outside the region, so that those at its edge end there.
        int rim = half + Rim;
        for (int at = -rim; at < rim; at += RimStep)
            foreach (var (x, y) in new[] { (at, -rim), (rim, at), (-at, rim), (-rim, -at) }) all.Add(new(cx + x, cy + y, CellUse.Rim, cx + x, cy + y));
        cells = new([.. all]);
    }

    // All layouts with good land for the homestead. The first one with room for the old track beside it counts.
    public static IEnumerable<Layout> All(RailScenario rules, uint seed, Relief wild)
    {
        for (int attempt = 0; attempt < 1000; attempt++)
        {
            var layout = new Layout(rules, seed, wild, attempt);
            // A small map has no layout with enough cells, which should not take long to find out.
            if (layout.cells.All.Count(c => c.Use != CellUse.Rim) >= layout.Kinds.Length && layout.Settle()) yield return layout;
        }
        throw new ArgumentException("There is no room for the actors on this map. Choose another seed or a larger map.");
    }

    // Chooses a random cell with good land for the homestead.
    private bool Settle()
    {
        var random = new Dice(seed, 0xAC70, attempt);
        foreach (int cell in Shuffle(Enumerable.Range(0, cells.All.Length).Where(i => cells.All[i].Use != CellUse.Rim), ref random).Take(12))
        {
            if (Natural(cell, [], false) is not { } spot) continue;
            spots.Add(cell, spot);
            Level(cell);
            Land = wild.Worked([.. works]);
            if (Room(cell)) { home = cell; return true; }
            spots.Clear();
            works.Clear();
            Land = wild;
        }
        return false;
    }

    // Finds and repairs the spots of all other cells and chooses who stands where. Null if too few cells have one. Places are in the
    // order of their kinds.
    public (Cells Cells, ImmutableArray<ActorState> Places, Access Access, Func<int, (int X, int Y)> Yard)? Finish()
    {
        var access = new Access(Land, cx, cy);
        var start = spots[home];
        access.SpreadFrom(start.YardX, start.YardY);

        // Those close to the homestead come first, so that passes lead from cell to cell.
        foreach (int cell in Enumerable.Range(0, cells.All.Length).Where(i => cells.All[i].Use != CellUse.Rim && i != home).OrderBy(i => double.Hypot(cells.All[i].X - start.X, cells.All[i].Y - start.Y)))
        {
            int before = works.Count;
            var taken = spots.Values.ToArray();
            if (Natural(cell, taken, true) is { } good) { spots.Add(cell, good); Level(cell); }
            else if (Easiest(cell, taken) is var (spot, work)) { spots.Add(cell, spot); works.Add(work); }
            else continue;
            Renew();
            // The slopes around the place can take the room of its yard. Then both share level ground.
            if (!Room(cell))
            {
                var both = Both(cell);
                Undo();
                works.Add(both);
                Renew();
            }
            if (AllReached()) continue;
            var (_, _, x, y) = spots[cell];
            var ground = works.Skip(before).FirstOrDefault(w => w.Line.Length == 2) ?? Both(cell);
            if (access.Pass(x, y, ground, (px, py) => taken.Any(s => double.Hypot(s.X - px, s.Y - py) < Apart)) is { } pass)
            {
                // The ground of the cell comes last, so that its own pass leaves it level.
                works.Insert(before, pass);
                // The slopes beside a pass could take the room of a yard on natural land.
                if (!works.Contains(ground)) works.Insert(before + 1, ground);
                Renew();
                if (AllReached()) continue;
            }
            // Nothing helped, so its land stays as it was.
            spots.Remove(cell);
            Undo();
            access.SpreadFrom(start.YardX, start.YardY);

            void Undo()
            {
                var undone = works[before..];
                works.RemoveRange(before, undone.Count);
                Land = wild.Worked([.. works]);
                foreach (var work in undone) access.Notice(Land, work);
            }

            void Renew()
            {
                Land = wild.Worked([.. works]);
                foreach (var work in works[before..]) access.Notice(Land, work);
                access.SpreadFrom(start.YardX, start.YardY);
            }
        }

        var kinds = Kinds;
        if (spots.Count < kinds.Length) return null;
        var order = Deal(kinds);
        ImmutableArray<ActorState> places = [.. kinds.Select((k, i) => Placement.New(i + 1, k, spots[order[i]].X, spots[order[i]].Y))];
        var used = order.ToHashSet();
        cells = new([.. cells.All.Select((c, i) => !spots.TryGetValue(i, out var s) ? c : new Cell(c.X, c.Y, used.Contains(i) ? CellUse.Place : CellUse.Empty, s.X, s.Y))]);
        return (cells, places, access, cell => (spots[cell].YardX, spots[cell].YardY));

        // A ground work must not close the way to a cell that could be reached before.
        bool AllReached() => spots.Keys.All(Reached);
        bool Reached(int cell) => access.Reaches(spots[cell].YardX, spots[cell].YardY);
    }

    // Gives each kind in turn the cell that suits it best. Places spread out, so each looks only at the half of the free cells that lies
    // farthest from all places before it, and takes the farthest among equals. The coal mine that the old track leads to
    // looks at the cells closest to the homestead instead. The lowest cell counts if everything else is equal.
    private List<int> Deal(ActorKind[] kinds)
    {
        const int close = 3;
        var order = new List<int> { home };
        var traits = spots.ToDictionary(s => s.Key, s => Siting.Traits(seed, wild, s.Value.X, s.Value.Y));
        var away = spots.Keys.Where(c => c != home).Order().ToDictionary(c => c, c => Away(c, home));
        foreach (var kind in kinds.Skip(1))
        {
            var free = order.Count == 1 ? away.OrderBy(a => a.Value).ThenBy(a => a.Key).Take(close) : away.OrderByDescending(a => a.Value).ThenBy(a => a.Key).Take((away.Count + 1) / 2);
            // Sorting keeps the order of equals.
            int next = free.OrderByDescending(a => Siting.Score(traits[a.Key], kind)).First().Key;
            away.Remove(next);
            order.Add(next);
            foreach (int cell in away.Keys.ToArray()) away[cell] = Math.Min(away[cell], Away(cell, next));
        }
        return order;
    }

    // Square metres, which are exact.
    private long Away(int a, int b) => (long)(spots[a].X - spots[b].X) * (spots[a].X - spots[b].X) + (long)(spots[a].Y - spots[b].Y) * (spots[a].Y - spots[b].Y);

    private ActorKind[] Kinds => rules.Rifts == RiftAmount.None ? Placement.Usual : [.. Placement.Usual, .. Placement.Strange];

    private static int[] Shuffle(IEnumerable<int> all, ref Dice random)
    {
        int[] order = [.. all];
        for (int i = order.Length - 1; i > 0; i--)
            if (random.Below(i + 1) is var k) (order[i], order[k]) = (order[k], order[i]);
        return order;
    }

    // Spots of a cell in random order.
    private IEnumerable<(int X, int Y)> Spots(int cell, IReadOnlyList<(int X, int Y, int YardX, int YardY)> taken)
    {
        var random = new Dice(seed, 0x5907 + cell, attempt);
        var middle = cells.All[cell];
        for (int tries = 0; tries < Tries * 4; tries++)
        {
            int x = middle.X + random.Below(121) * 10 - 600, y = middle.Y + random.Below(121) * 10 - 600;
            if (cells.At(x, y) != cell || cells.Margin(x, y) < Edge || taken.Any(s => double.Hypot(s.X - x, s.Y - y) < Apart) || works.Any(w => w.Line.Length > 2 && w.From(x, y).Away < PassAway)) continue;
            if (rules.Width is { } w && Math.Abs(x) + PlaceGround.Usual > w / 2 || rules.Height is { } h && Math.Abs(y) + PlaceGround.Usual > h / 2) continue;
            yield return (x, y);
        }
    }

    // A good spot on the land as it is: the first one, or the best one for what the land offers. The earlier one counts among equals.
    private (int X, int Y, int YardX, int YardY)? Natural(int cell, IReadOnlyList<(int X, int Y, int YardX, int YardY)> taken, bool best)
    {
        var fitting = Spots(cell, taken).Take(Tries).Where(s => Placement.Fits(Land, s.X, s.Y));
        if (best) fitting = fitting.OrderByDescending(s => Siting.Calling(Siting.Traits(seed, wild, s.X, s.Y)));
        foreach (var (x, y) in fitting)
            if (Yard(x, y) is { } yard && (!Shore(x, y) || LevelAt(Land, x, y) == null)) return (x, y, yard.X, yard.Y);
        return null;
    }

    // Water stays where it is and so does the land close to it, so no ground work can help there.
    private bool Shore(double x, double y) => !Land.Water.IsDry && Enumerable.Range(0, 9).Any(i => Land.Water.At(x + (i == 8 ? 0 : 60 * Math.Cos(i * Math.PI / 4)), y + (i == 8 ? 0 : 60 * Math.Sin(i * Math.PI / 4))) > Relief.ShoreAt);

    // Whether there is still room for a yard on the ground of the place. The place it is at can change.
    private bool Room(int cell)
    {
        var (x, y, _, _) = spots[cell];
        if (Yard(x, y, new(seed, Land, x, y)) is not { } yard) return false;
        spots[cell] = (x, y, yard.X, yard.Y);
        return true;
    }

    // Nearly level land for a yard on the ground of a place, along its edge or leading away from it.
    private (int X, int Y)? Yard(int x, int y, PlaceGround? ground = null)
    {
        double height = Land.At(x, y).Height;
        for (int turn = 0; turn < 12; turn++)
            foreach (int away in YardAway)
            {
                var (sin, cos) = Math.SinCos(turn * Math.PI / 6);
                double mx = x + cos * away, my = y + sin * away;
                if (Math.Abs(Land.At(mx, my).Height - height) <= 5 && ground?.Holds(mx, my) != false && (Room(-sin, cos) || Room(cos, sin))) return ((int)Math.Round(mx), (int)Math.Round(my));

                bool Room(double ux, double uy)
                {
                    var (low, high) = (double.MaxValue, double.MinValue);
                    for (int a = -3; a <= 3; a++)
                        for (int b = -2; b <= 2; b++)
                        {
                            var at = Land.At(mx + ux * a * 15 - uy * b * 12, my + uy * a * 15 + ux * b * 12);
                            (low, high) = (Math.Min(low, at.Height), Math.Max(high, at.Height));
                            if (!at.Usable || high - low > YardUneven) return false;
                        }
                    return true;
                }
            }
        return null;
    }

    // The spot for a place and its yard that needs the least work, with that work.
    private ((int X, int Y, int YardX, int YardY) Spot, Groundwork Work)? Easiest(int cell, IReadOnlyList<(int X, int Y, int YardX, int YardY)> taken)
    {
        ((int, int, int, int) Spot, Groundwork Work)? best = null;
        double least = double.MaxValue;
        foreach (var (x, y) in Spots(cell, taken).Take(Tries))
        {
            // Far too high for any work, whatever lies around it.
            double plain = Land.Plain(x, y);
            if (Land.Alone(x / Relief.Cell, y / Relief.Cell) - plain > Highest + Deepest) continue;
            for (int turn = 0; turn < 8; turn++)
            {
                var (sin, cos) = Math.SinCos(turn * Math.PI / 4);
                int yx = (int)Math.Round(x + cos * YardAway[0]), yy = (int)Math.Round(y + sin * YardAway[0]);
                double sum = 0, low = double.MaxValue, high = double.MinValue;
                bool bad = false;
                for (int a = -1; a <= 4 && !bad; a++)
                    for (int b = -1; b <= 1 && !bad; b++)
                    {
                        double px = x + cos * a * 40 - sin * b * 45, py = y + sin * a * 40 + cos * b * 45, height = Land.Alone((long)Math.Round(px / Relief.Cell), (long)Math.Round(py / Relief.Cell));
                        // Shores keep their land.
                        bad = Land.Water.At(px, py) > Relief.ShoreAt;
                        (sum, low, high) = (sum + height, Math.Min(low, height), Math.Max(high, height));
                        // Half of the difference has to be moved at least.
                        bad |= high - low > 2 * Deepest;
                    }
                double level = sum / 18, most = Math.Max(high - level, level - low), above = level - plain, cost = most + 2 * Math.Max(0, above - High) + 2 * Math.Max(0, -5 - above);
                if (bad || most > Deepest || above > Highest || cost >= least) continue;
                int reach = Groundwork.ReachFor(WideRadius, most);
                if (taken.Any(s => double.Hypot(s.X - x, s.Y - y) < reach + 100 || double.Hypot(s.X - yx, s.Y - yy) < reach + 100)) continue;
                int mm = (int)Math.Round(level * 1000);
                (least, best) = (cost, ((x, y, yx, yy), new([new(x, y, mm), new(yx, yy, mm)], WideRadius, reach)));
            }
        }
        return best;
    }

    // Level ground below a place and its yard, where the land is nearly level already.
    private Groundwork Both(int cell)
    {
        var (x, y, yx, yy) = spots[cell];
        double here = Land.At(x, y).Height, there = Land.At(yx, yy).Height;
        int mm = (int)Math.Round((here + there) * 500);
        return new([new(x, y, mm), new(yx, yy, mm)], WideRadius, Groundwork.ReachFor(WideRadius, Math.Abs(here - there) / 2 + YardUneven));
    }

    // Level ground below a place, half cut and half filled.
    private void Level(int cell)
    {
        var (x, y, _, _) = spots[cell];
        if (LevelAt(Land, x, y) is { } work) works.Add(work);
    }

    public static Groundwork? LevelAt(Relief land, int x, int y)
    {
        double sum = 0, low = double.MaxValue, high = double.MinValue;
        int count = 0;
        for (int dy = -PlaceRadius; dy <= PlaceRadius; dy += 15)
            for (int dx = -PlaceRadius; dx <= PlaceRadius; dx += 15)
            {
                double height = land.At(x + dx, y + dy).Height;
                (sum, low, high, count) = (sum + height, Math.Min(low, height), Math.Max(high, height), count + 1);
            }
        double level = sum / count;
        return high - low < 0.2 ? null : new([new(x, y, (int)Math.Round(level * 1000))], PlaceRadius, Groundwork.ReachFor(PlaceRadius, Math.Max(high - level, level - low)));
    }
}
