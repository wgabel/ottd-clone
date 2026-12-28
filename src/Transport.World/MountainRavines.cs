namespace Transport.World;

// Numbers of the ravines in the mountains of the game, in metres unless they say otherwise. The mountains are those of the game without any
// change, and ravines are cut into them. Only the tear workshop makes such land. No game has it.
public sealed record MountainRavineRecipe : LandRecipe
{
    // The kind of mountains that stands everywhere, or none for all of them as in a game.
    public MountainKind? Shown { get; init; }

    // Usual distance between two ravines. Region is the size of the parts of the world that have one kind of ravine or the other.
    public double Between { get; init; } = 1050;
    public double Region { get; init; } = 6500;
    // How far ravines turn away from the straight way down, from 0 to 1.
    public double Winding { get; init; } = 0.5;
    // How uneven the edges are.
    public double Edges { get; init; } = 14;
    public double Growth { get; init; } = 1;

    // Ravines made by water. They begin sharp and narrow high up, get wider downwards and end in a dry delta level with the plain.
    // Climb is how far up they begin, as a share of the height of the summit above them. Depth is measured from the slope beside them.
    public bool Watered { get; init; } = true;
    public double Climb { get; init; } = 0.75;
    public double WaterDepth { get; init; } = 70;
    public double WaterFloor { get; init; } = 60;
    public double WaterSides { get; init; } = 110;
    public double SideRavines { get; init; } = 3;
    public double Delta { get; init; } = 650;

    // Cracks in the plain that reach into the foot of a mountain. They have the edges of craters.
    public bool Cracked { get; init; } = true;
    public double CrackLength { get; init; } = 3000;
    public double CrackDepth { get; init; } = 45;
    public double CrackFloor { get; init; } = 50;
    public double CrackSides { get; init; } = 110;
    public double Forks { get; init; } = 0.5;

    internal MixedRecipe Mountains => MixedRecipe.Game with { Mix = MixedRecipe.Game.Mix with { Shown = Shown } };
    internal override double Highest => Mountains.Highest;
    internal override double Ashen => Mountains.Ashen;
    internal override double Lowest => Math.Min(Cracked ? -CrackDepth * 1.2 : 0, Watered ? -MountainRavineShapes.Channel : 0);
    // The workshop shows medium height in a world without other mountains.
    internal override double Scale(LandShape shape) => 1;
    internal override ILandShapes Shapes(uint seed) => new MountainRavineShapes(seed, this);
}

// Height of the mountains of the game with ravines. It is a formula of the seed and the place and uses only arithmetic that gives the same result
// on every machine.
internal sealed class MountainRavineShapes(uint seed, MountainRavineRecipe recipe) : ILandShapes
{
    // How deep the channels of a delta are at most.
    internal const double Channel = 4;
    // Ravines are drawn in straight pieces of this length. None gets further than Far from where it begins, side ravines included.
    private const double Pace = 70, Far = 6000;
    // Pieces are listed by squares, so that a place only looks at those around it.
    private const double Square = 400;
    // Lower mountains have no ravines made by water, in metres.
    private const double Smallest = 90;
    // Silt covers this much land beside the last channels of a delta. It covers more where they part, which fills the fan between them.
    private const double Banks = 45, FanBanks = 110;

    private enum Kind { Water, Crack, Delta }
    // A piece of a ravine from A to B. Floor is its height above the plain and Wide half the width of its floor.
    private readonly record struct Piece(Kind Kind, double Ax, double Ay, double Bx, double By, double FloorA, double FloorB, double WideA, double WideB, double Banks = Banks);
    // Where a ravine begins. Rank decides which of two that are too close stays.
    private sealed record Start(double X, double Y, bool Water, double Rank);
    private sealed record Ravine(double X, double Y, double Reach, Piece[] Pieces);

    private readonly ILandShapes mountains = recipe.Mountains.Shapes(seed);
    private readonly uint key = Noise.Mix(unchecked(seed + 0x7137449bu));
    private Memory<Start>? starts;
    private Memory<Ravine>? ravines;
    private Memory<Piece[]>? squares;
    private Memory<Start> Starts => starts ??= new(1 << 12, Begin);
    private Memory<Ravine> Ravines => ravines ??= new(1 << 12, Carve);
    private Memory<Piece[]> Squares => squares ??= new(1 << 13, Gather);

    // From about -1 to 1. Noise is always 0 at the corners of its grid, so each begins at another place in it.
    private double Wave(double x, double y, double size, uint k)
    {
        uint own = Noise.Mix(unchecked(key + k));
        return 1.6 * Noise.Smooth(own, x / size + Noise.Mix(own ^ 6) / 4294967296.0, y / size + Noise.Mix(own ^ 7) / 4294967296.0);
    }

    // The land without ravines.
    private double Land(double x, double y) => mountains.Height(x, y);

    // How deep inside a region of mountains a place is. The plain begins where it is 0, and less is farther out.
    private double Inside(double x, double y) => WorldMaps.Mountains.At(seed, x, y, recipe.Mountains.Alpine.RegionSize) - recipe.Mountains.Alpine.Plain;

    // The way out of the mountains. Rise is how much Inside changes on every metre.
    private (double X, double Y) Out(double x, double y, out double rise)
    {
        const double e = 40;
        double here = Inside(x, y), gx = (here - Inside(x + e, y)) / e, gy = (here - Inside(x, y + e)) / e;
        rise = Math.Sqrt(gx * gx + gy * gy);
        return rise > 1e-9 ? (gx / rise, gy / rise) : (1, 0);
    }

    private static (double X, double Y) Turned(double x, double y, double turns)
    {
        var (c, s) = Lines.Way(turns);
        return (x * c - y * s, x * s + y * c);
    }

    // The way that water takes: down the slope into the valleys, and on the whole out of the mountains.
    private (double X, double Y) Down(double x, double y, double outwards)
    {
        const double e = 45;
        double gx = Land(x - e, y) - Land(x + e, y), gy = Land(x, y - e) - Land(x, y + e), g = Math.Sqrt(gx * gx + gy * gy);
        var (ox, oy) = Out(x, y, out _);
        // Gentle land has little to say.
        double much = Math.Min(1, g / 25) / Math.Max(g, 1e-9);
        (gx, gy) = (gx * much + outwards * ox, gy * much + outwards * oy);
        g = Math.Sqrt(gx * gx + gy * gy);
        return g < 0.05 ? (ox, oy) : (gx / g, gy / g);
    }

    private Luck LuckOf(long i, long j, uint k) => new(Noise.Mix(unchecked(Noise.Mix(key ^ k ^ (uint)i) + (uint)j)));

    // Every cell looks for one place. Water begins at the highest of some places, and a crack at the foot of the mountains.
    private Start? Begin(long i, long j)
    {
        if (!recipe.Watered && !recipe.Cracked) return null;
        var luck = LuckOf(i, j, 0x428a2f98u);
        double rank = luck.Next(), deep = 0.02, size = recipe.Between, best = 0;
        bool water = recipe.Watered && (!recipe.Cracked || Wave((i + 0.5) * size, (j + 0.5) * size, recipe.Region, 60) > 0);
        Start? found = null;
        for (int n = 0; n < 16; n++)
        {
            double x = (i + luck.Next()) * size, y = (j + luck.Next()) * size, inside = Inside(x, y);
            if (water)
            {
                if (inside > 0 && Land(x, y) is var h && h > Math.Max(best, Smallest)) (best, found) = (h, new(x, y, true, rank));
                continue;
            }
            // Slides along the slope to where the mountain begins, unless that is too far.
            double ox = x, oy = y;
            for (int k = 0; k < 6 && found == null; k++)
            {
                var (dx, dy) = Out(x, y, out double rise);
                double move = (Inside(x, y) - deep) / Math.Max(rise, 1e-5);
                (x, y) = (x + move * dx, y + move * dy);
                if ((x - ox) * (x - ox) + (y - oy) * (y - oy) > 0.36 * size * size) break;
                if (Math.Abs(move) < 8) found = Foot(x, y, rank);
            }
            if (found != null) break;
        }
        return found;
    }

    // Regions of mountains are wider than what stands in them, so a crack goes inwards until the land really rises.
    private Start? Foot(double x, double y, double rank)
    {
        for (int k = 0; k < 10; k++)
        {
            if (Land(x, y) > 60) return new(x, y, false, rank);
            var (dx, dy) = Out(x, y, out _);
            (x, y) = (x - 80 * dx, y - 80 * dy);
        }
        return null;
    }

    private Ravine? Carve(long i, long j)
    {
        if (Starts.Get(i, j) is not { } start) return null;
        // Of two that begin close together one stays. Cracks are long and need more room.
        for (long b = j - 3; b <= j + 3; b++)
        for (long a = i - 3; a <= i + 3; a++)
        {
            if (Starts.Get(a, b) is not { } other || other.Rank <= start.Rank) continue;
            double apart = (start.Water && other.Water ? 0.75 : 1.7) * recipe.Between;
            if ((other.X - start.X) * (other.X - start.X) + (other.Y - start.Y) * (other.Y - start.Y) < apart * apart) return null;
        }
        var luck = LuckOf(i, j, 0x71374491u);
        List<Piece> pieces = [];
        if (start.Water) Water(start, ref luck, pieces); else Crack(start, ref luck, pieces);
        if (pieces.Count == 0) return null;
        double reach = 0;
        foreach (var p in pieces) reach = Math.Max(reach, Math.Max(Away(p.Ax, p.Ay), Away(p.Bx, p.By)));
        return new(start.X, start.Y, reach, [.. pieces]);

        double Away(double x, double y) => Math.Sqrt((x - start.X) * (x - start.X) + (y - start.Y) * (y - start.Y));
    }

    private readonly record struct Point(double X, double Y, double Land);

    // Follows the slope from a place, or climbs it. It stops after so many metres, or where stop says so. Turns is the angle to the slope.
    private List<Point> Walk(double x, double y, double turns, double length, Func<double, double, double, bool> stop)
    {
        List<Point> way = [];
        double hx = 0, hy = 0;
        for (int k = 0; k <= length / Pace; k++)
        {
            double land = Land(x, y);
            way.Add(new(x, y, land));
            if (stop(x, y, land)) break;
            // The longer it takes, the more it wants to get out, or it would stay in a hollow between mountains.
            var (dx, dy) = Down(x, y, 0.45 + 0.025 * k);
            (dx, dy) = Turned(dx, dy, turns + Sway(x, y, 0.5));
            // Keeps some of its direction, or it would jump from side to side in a narrow valley.
            (hx, hy) = (0.55 * hx + dx, 0.55 * hy + dy);
            double l = Math.Sqrt(hx * hx + hy * hy);
            if (l < 1e-6) break;
            (hx, hy) = (hx / l, hy / l);
            (x, y) = (x + hx * Pace, y + hy * Pace);
        }
        return way;
    }

    // Goes on in a direction and turns slowly, away from mountains.
    private List<Point> Wander(double x, double y, (double X, double Y) way, double length)
    {
        List<Point> all = [];
        bool plain = false;
        for (int k = 0; k <= length / Pace; k++)
        {
            double land = Land(x, y), inside = Inside(x, y);
            all.Add(new(x, y, land));
            // Ends where the next mountain begins.
            if (plain && land > 6) break;
            plain |= land < 1;
            var (ox, oy) = Out(x, y, out _);
            double push = 0.12 * Lines.Step(-0.12, 0.02, inside);
            (double wx, double wy) = (way.X + push * ox, way.Y + push * oy);
            double l = Math.Sqrt(wx * wx + wy * wy);
            way = (wx / l, wy / l);
            var (dx, dy) = Turned(way.X, way.Y, Sway(x, y, 1));
            (x, y) = (x + dx * Pace, y + dy * Pace);
        }
        return all;
    }

    // How far a ravine turns aside at a place, in turns.
    private double Sway(double x, double y, double much) => much * recipe.Winding * (0.3 * Wave(x, y, 900, 26) + 0.12 * Wave(x, y, 330, 27));

    // Water runs from the start down to the plain. Floors never rise on the way down.
    private void Water(Start start, ref Luck luck, List<Piece> pieces)
    {
        double size = luck.Between(0.7, 1.2);
        int plain = 0;
        var way = Walk(start.X, start.Y, 0, 0.8 * Far, (_, _, land) => (plain = land < 0.5 ? plain + 1 : 0) == 2);
        // Begins below the summit.
        double top = way.Max(p => p.Land) * recipe.Climb;
        way.RemoveRange(0, Math.Max(0, way.FindIndex(p => p.Land <= top) - 1));
        int last = way.Count - 1;
        if (plain < 2 || last < 5) return;
        // Low and short ones carried less water.
        size *= Math.Min(1, 0.4 + top / 500) * Math.Min(1, 0.6 + last * Pace / 4000);
        var (floors, wides) = Bed(way, last, size, 0, recipe.WaterFloor / 2 * size);
        // Side ravines come down to the floor of the large one, so they always meet it.
        for (int n = 0; n < 6; n++)
        {
            double chance = luck.Next(), where = luck.Between(0.2, 0.75), turn = luck.Between(0.07, 0.13) * (n % 2 == 0 ? 1 : -1), length = luck.Between(400, 1100), part = luck.Between(0.4, 0.7);
            if (chance * 6 >= recipe.SideRavines) continue;
            int from = (int)(where * last);
            // Up the slope and to the side. A walk upwards is one downwards that turned half around.
            var up = Walk(way[from].X, way[from].Y, 0.5 + turn, length, (_, _, land) => land > top * 1.2);
            if (up.Count < 5) continue;
            up.Reverse();
            var (f, w) = Bed(up, up.Count - 1, size * part, floors[from], Math.Min(wides[from], recipe.WaterFloor / 2 * size * part));
            Join(Kind.Water, up, f, w, pieces);
        }
        Join(Kind.Water, way, floors, wides, pieces);
        if (recipe.Delta < Pace) return;
        var (ex, ey, _) = way[last];
        var (bx, by, _) = way[last - 2];
        double l = Math.Sqrt((ex - bx) * (ex - bx) + (ey - by) * (ey - by));
        // Away from the mountain, whatever the last bend did.
        var (ox, oy) = Out(ex, ey, out _);
        double fx = (ex - bx) / l + 1.5 * ox, fy = (ey - by) / l + 1.5 * oy, fl = Math.Sqrt(fx * fx + fy * fy);
        Fan(ex, ey, fx / fl, fy / fl, recipe.Delta * size, wides[last], 0, ref luck, pieces);
    }

    // The floor and half the width along a way down. The land beside it is the slope, so it is cut to a depth below that.
    private (double[] Floors, double[] Wides) Bed(List<Point> way, int last, double size, double least, double wide)
    {
        double[] floors = new double[last + 1], wides = new double[last + 1];
        double floor = way[0].Land;
        for (int k = 0; k <= last; k++)
        {
            double t = k / (double)last;
            floor = Math.Max(least, Math.Min(floor, way[k].Land - recipe.WaterDepth * size * Lines.Step(0, 0.35, t)));
            (floors[k], wides[k]) = (floor, 2 + (wide - 2) * t * Math.Sqrt(t));
        }
        // A side ravine must come out level with the large one.
        for (int k = last, n = 0; k >= 0; k--, n++) floors[k] = Math.Min(floors[k], least + n * Pace * 0.6);
        return (floors, wides);
    }

    // Channels of a delta. Each splits into two that are narrower and shallower, and the last ones run out.
    private void Fan(double x, double y, double dx, double dy, double length, double wide, int depth, ref Luck luck, List<Piece> pieces)
    {
        const int splits = 3;
        double part = length * (depth == 0 ? 0.1 : 0.3) * luck.Between(0.8, 1.2), bend = luck.Between(-0.04, 0.04);
        int steps = 3;
        double end = depth == splits ? 0 : wide * 0.68, floor = -Channel * Deep(depth), next = -Channel * Deep(depth + 1);
        for (int k = 0; k < steps; k++)
        {
            double nx = x + dx * part / steps, ny = y + dy * part / steps, a = k / (double)steps, b = (k + 1) / (double)steps;
            if (depth > 0 && Land(nx, ny) > 1) return;
            pieces.Add(new(Kind.Delta, x, y, nx, ny, floor + (next - floor) * a, floor + (next - floor) * b, wide + (end - wide) * a, wide + (end - wide) * b, FanBanks + (Banks - FanBanks) * depth / splits));
            (x, y) = (nx, ny);
            (dx, dy) = Turned(dx, dy, bend / steps);
        }
        if (depth == splits) return;
        double open = depth == 0 ? 0.075 : 0.045;
        for (int side = -1; side <= 1; side += 2)
        {
            var (ax, ay) = Turned(dx, dy, side * open * luck.Between(0.7, 1.3));
            Fan(x, y, ax, ay, length * luck.Between(0.8, 1.1), end, depth + 1, ref luck, pieces);
        }

        // From the level of the plain, where the ravine ends, to the deepest channels and back.
        static double Deep(int depth) => depth switch { 0 => 0, 1 => 1, 2 => 0.8, 3 => 0.55, _ => 0 };
    }

    // From the foot of the mountain out into the plain, at a slant.
    private void Crack(Start start, ref Luck luck, List<Piece> pieces)
    {
        double size = luck.Between(0.7, 1.2), length = Math.Min(0.6 * Far, recipe.CrackLength * luck.Between(0.6, 1.3));
        double slant = luck.Between(0.03, 0.17) * (luck.Next() < 0.5 ? -1 : 1), fork = luck.Next(), where = luck.Between(0.3, 0.6), aside = luck.Between(0.07, 0.13) * (luck.Next() < 0.5 ? -1 : 1), part = luck.Between(0.25, 0.5);
        var (ox, oy) = Out(start.X, start.Y, out _);
        var way = Wander(start.X, start.Y, Turned(ox, oy, slant), length);
        int last = way.Count - 1;
        if (last < 12 || way[last / 2].Land > 1) return;
        double deepest = recipe.CrackDepth * size, wide = recipe.CrackFloor / 2 * size;
        double[] floors = new double[last + 1], wides = new double[last + 1];
        double floor = way[0].Land;
        for (int k = 0; k <= last; k++)
        {
            double t = k / (double)last, taper = Lines.Step(0, 0.22, 1 - t);
            floor = Math.Min(floor, way[k].Land - (deepest + way[k].Land) * Lines.Step(0, 0.25, t));
            // Water has no part in it, so the floor may rise at the far end.
            (floors[k], wides[k]) = (Math.Max(floor, -deepest * taper), wide * (0.25 + 0.75 * Lines.Step(0, 0.3, t)) * (0.2 + 0.8 * taper));
        }
        Join(Kind.Crack, way, floors, wides, pieces);
        if (fork >= recipe.Forks) return;
        int from = (int)(where * last);
        var (ax, ay, _) = way[from - 1];
        double al = Math.Sqrt((way[from].X - ax) * (way[from].X - ax) + (way[from].Y - ay) * (way[from].Y - ay));
        var branch = Wander(way[from].X, way[from].Y, Turned((way[from].X - ax) / al, (way[from].Y - ay) / al, aside), length * part);
        if (branch.Count < 6) return;
        double[] f = new double[branch.Count], w = new double[branch.Count];
        for (int k = 0; k < branch.Count; k++)
        {
            double left = Lines.Step(0, 0.7, 1 - k / (branch.Count - 1.0));
            (f[k], w[k]) = (Math.Min(floors[from] * left, branch[k].Land), wides[from] * (0.2 + 0.6 * left));
        }
        Join(Kind.Crack, branch, f, w, pieces);
    }

    private static void Join(Kind kind, List<Point> way, double[] floors, double[] wides, List<Piece> pieces)
    {
        for (int k = 1; k < floors.Length; k++)
            pieces.Add(new(kind, way[k - 1].X, way[k - 1].Y, way[k].X, way[k].Y, floors[k - 1], floors[k], wides[k - 1], wides[k]));
    }

    // Walls end at the latest this far from the floor. Usually they meet the slope sooner.
    private double Walls(Kind kind) => kind switch
    {
        Kind.Water => 3.5 * recipe.WaterDepth * 100 / recipe.WaterSides,
        Kind.Crack => 3.5 * recipe.CrackDepth * 100 / recipe.CrackSides,
        _ => 3 * Channel
    };

    // How far from its middle a piece changes the land.
    private double Beside(in Piece p) => (1.6 * Math.Max(p.WideA, p.WideB) + 1.6 * recipe.Edges + (p.Kind == Kind.Delta ? p.Banks : Walls(p.Kind) + (p.Kind == Kind.Crack ? 1.5 * recipe.CrackDepth * 1.2 : 0)));

    private Piece[] Gather(long i, long j)
    {
        double x = (i + 0.5) * Square, y = (j + 0.5) * Square;
        long around = (long)Math.Ceiling(Far / recipe.Between) + 1, ci = (long)Math.Floor(x / recipe.Between), cj = (long)Math.Floor(y / recipe.Between);
        List<Piece> near = [];
        for (long b = cj - around; b <= cj + around; b++)
        for (long a = ci - around; a <= ci + around; a++)
        {
            // Most cells have no ravine that gets here, which their start alone can tell.
            if (Starts.Get(a, b) is not { } s || (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y) > (Far + 1500) * (Far + 1500)) continue;
            if (Ravines.Get(a, b) is not { } r) continue;
            foreach (var p in r.Pieces)
                if (Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out _) < Beside(p) + Square * 0.7072) near.Add(p);
        }
        return [.. near];
    }

    private Piece[] Near(double x, double y) => Squares.Get((long)Math.Floor(x / Square), (long)Math.Floor(y / Square))!;

    // What the ravines do to a place, and how much silt a delta left there from 0 to 1.
    private Cuts Cut(double x, double y, double land, out double silt)
    {
        var cuts = new Cuts(recipe.CrackSides);
        silt = 0;
        var near = Near(x, y);
        if (near.Length == 0) return cuts;
        double edge = recipe.Edges * (Wave(x, y, 230, 50) + 0.5 * Wave(x, y, 100, 51)), uneven = 1 + 0.5 * Wave(x, y, 420, 52);
        foreach (var p in near)
        {
            double d = Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out double t);
            if (d > Beside(p)) continue;
            double sides = p.Kind == Kind.Water ? recipe.WaterSides : recipe.CrackSides;
            if (p.Kind != Kind.Delta && Downhill(p, x, y, d, 0.6 * sides / 100, ref t, out double shifted)) d = shifted;
            double wide = p.WideA + (p.WideB - p.WideA) * t, deep = land - p.FloorA - (p.FloorB - p.FloorA) * t;
            // Narrow parts have quiet edges, or they would break into pieces.
            double away = d - wide * uneven + edge * Math.Min(1, wide / 12);
            if (p.Kind == Kind.Delta)
            {
                // It lies on the plain and never cuts into the mountain beside it.
                double level = Math.Max(0, 1 - land / 8);
                silt = Math.Max(silt, level * (1 - Math.Max(0, away) / p.Banks));
                cuts.Add((deep - land) * level, away, 3 * Channel, 0, 0);
                continue;
            }
            double walls = Math.Min(deep * 100 / sides, Walls(p.Kind));
            if (p.Kind == Kind.Crack) cuts.Add(deep, away, walls, Cuts.Rim * Math.Min(deep, recipe.CrackDepth), 1);
            else
            {
                cuts.Add(deep, away, walls, 0, 1);
                // Silt begins where the ravine leaves the mountain.
                double low = 1 - (p.FloorA + (p.FloorB - p.FloorA) * t) / 6;
                if (low > 0) silt = Math.Max(silt, low * (1 - Math.Max(0, away) / Banks));
            }
        }
        return cuts;
    }

    // Where a floor is steep, the wall beside a place belongs to a part of the floor further down. Looking straight across would leave a
    // notch at the end of every piece.
    private bool Downhill(in Piece p, double x, double y, double d, double wall, ref double t, out double shifted)
    {
        double dx = p.Bx - p.Ax, dy = p.By - p.Ay, length = Math.Sqrt(dx * dx + dy * dy), fall = (p.FloorA - p.FloorB) / length;
        shifted = d;
        if (fall <= 0 || d < 1e-6) return false;
        double along = ((x - p.Ax) * dx + (y - p.Ay) * dy) / length, across = Math.Abs((x - p.Ax) * dy - (y - p.Ay) * dx) / length;
        fall = Math.Min(fall, 0.85 * wall);
        t = Math.Min(1, Math.Max(0, (along + across * fall / Math.Sqrt(wall * wall - fall * fall)) / length));
        shifted = Math.Sqrt(across * across + (along - t * length) * (along - t * length));
        return true;
    }

    public bool Torn(double x, double y, double radius)
    {
        for (long b = (long)Math.Floor((y - radius) / Square); b <= (long)Math.Floor((y + radius) / Square); b++)
        for (long a = (long)Math.Floor((x - radius) / Square); a <= (long)Math.Floor((x + radius) / Square); a++)
            foreach (var p in Squares.Get(a, b)!)
                if (Lines.Distance(x, y, p.Ax, p.Ay, p.Bx, p.By, out _) < Beside(p) + radius) return true;
        return false;
    }

    public double Height(double x, double y)
    {
        double land = Land(x, y);
        return land - Cut(x, y, land, out _).Fall;
    }

    public double Wild(double x, double y)
    {
        if (recipe.Growth == 0 || Near(x, y).Length == 0) return 0;
        // Silt is bare.
        double grown = Cut(x, y, Land(x, y), out double silt).Overgrown(Wave(x, y, 45, 53));
        return recipe.Growth * grown * (1 - Lines.Step(0, 0.5, silt));
    }

    public double Silt(double x, double y)
    {
        if (Near(x, y).Length == 0) return 0;
        Cut(x, y, Land(x, y), out double silt);
        return silt;
    }

    // Ravines change the height and the slope of the land, and what grows on it follows from those as everywhere.
    public double TreeLine(LandShape shape, double x, double y) => mountains.TreeLine(shape, x, y);
    public double Bareness(LandShape shape, double x, double y, double height, double slope) => mountains.Bareness(shape, x, y, height, slope);
    public RockMix Rocks(double x, double y) => mountains.Rocks(x, y);

    // The closest ravine.
    public (double X, double Y)? Sight(double x, double y)
    {
        double size = recipe.Between;
        long i = (long)Math.Floor(x / size), j = (long)Math.Floor(y / size);
        for (long ring = 0; ring * size < 40000; ring++)
        for (long b = -ring; b <= ring; b++)
        for (long a = -ring; a <= ring; a += Math.Abs(b) == ring ? 1 : Math.Max(1, 2 * ring))
            if (Ravines.Get(i + a, j + b) is { } r) return (r.Pieces.Average(p => p.Ax), r.Pieces.Average(p => p.Ay));
        return null;
    }
}
