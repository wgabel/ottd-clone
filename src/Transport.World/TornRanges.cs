namespace Transport.World;

// Numbers of long mountain ranges with ravines, in metres unless they say otherwise. Only the tear workshop makes such land. No game
// has it. One map of heights decides everything: where ranges stand, how ridges run down from them and where ravines begin.
// One warp bends all of it together. The steps are in the order in which TornShapes takes them.
public sealed record TornRecipe : LandRecipe
{
    // A range follows the lines where a very large noise is 0. Spacing is the size of that noise and Share how much of a line has a range.
    public double Spacing { get; init; } = 11000;
    public double Share { get; init; } = 0.6;
    // From the crest to the foot, usually.
    public double Width { get; init; } = 3000;
    public double Height { get; init; } = 900;

    // Ridges and beds that run down the slope. Smaller ones branch off the large ones.
    public bool Ridged { get; init; } = true;
    public double RidgeSize { get; init; } = 2300;
    public double Ridges { get; init; } = 1;
    public double Branches { get; init; } = 1;

    // Domain warping. Everything moves to the side by about so many metres at most, in shapes of the given size.
    public bool Warped { get; init; } = true;
    public double Bend { get; init; } = 1250;
    public double BendSize { get; init; } = 5200;
    public double Folds { get; init; } = 360;
    public double FoldSize { get; init; } = 1700;
    public double Ragged { get; init; } = 110;

    public bool Rough { get; init; } = true;
    public double Roughness { get; init; } = 50;

    // Usual distance between two ravines. Region is the size of the parts of the world that have one kind of ravine or the other.
    public double Between { get; init; } = 1300;
    public double Region { get; init; } = 6500;
    // How far ravines turn away from the straight way down, from 0 to 1.
    public double Winding { get; init; } = 0.5;
    // How uneven the edges are.
    public double Edges { get; init; } = 14;
    public double Growth { get; init; } = 1;

    // Ravines made by water. They begin sharp and narrow high up, get wider downwards and end in a dry delta level with the plain.
    // Climb is how far up the mountain they begin, as a share. Depth is measured from the slope beside them.
    public bool Watered { get; init; } = true;
    public double Climb { get; init; } = 0.78;
    public double WaterDepth { get; init; } = 70;
    public double WaterFloor { get; init; } = 60;
    public double WaterSides { get; init; } = 110;
    public double SideRavines { get; init; } = 3;
    public double Delta { get; init; } = 800;

    // Cracks in the plain that reach into the foot of a mountain. They have the edges of craters.
    public bool Cracked { get; init; } = true;
    public double CrackLength { get; init; } = 3000;
    public double CrackDepth { get; init; } = 45;
    public double CrackFloor { get; init; } = 50;
    public double CrackSides { get; init; } = 110;
    public double Forks { get; init; } = 0.5;

    // Trees end at this height, and land steeper than this many percent is rock, sooner high up.
    public double GrowthLine { get; init; } = 450;
    public double GrowthSlope { get; init; } = 85;

    internal override double Highest => Height * 1.3 + (Rough ? Roughness : 0);
    internal override double Ashen => Height;
    internal override double Lowest => Math.Min(Cracked ? -CrackDepth : 0, Watered ? -TornShapes.Channel : 0);
    // The workshop shows it at full height in a world without other mountains.
    internal override double Scale(LandShape shape) => 1;
    internal override ILandShapes Shapes(uint seed) => new TornShapes(seed, this);
}

// Height of the land with ranges. It is a formula of the seed and the place and uses only arithmetic that gives the same result
// on every machine.
internal sealed class TornShapes(uint seed, TornRecipe recipe) : ILandShapes
{
    // How deep the channels of a delta are at most.
    internal const double Channel = 4;
    // Ravines are drawn in straight pieces of this length. None gets further than Far from where it begins, side ravines included.
    private const double Pace = 70, Far = 6000;
    // Pieces are listed by squares, so that a place only looks at those around it.
    private const double Square = 400;
    // The warp can squeeze the land, which makes ravines look wider before it. More than this is ignored.
    private const double Squeeze = 2.5;
    // Silt covers this much land beside the last channels of a delta. It covers more where they part, which fills the fan between them.
    private const double Banks = 45, FanBanks = 110;

    private enum Kind { Water, Crack, Delta }
    // A piece of a ravine from A to B. Floor is its height above the plain and Wide half the width of its floor.
    private readonly record struct Piece(Kind Kind, double Ax, double Ay, double Bx, double By, double FloorA, double FloorB, double WideA, double WideB, double Banks = Banks);
    // Where a ravine begins. Rank decides which of two that are too close stays.
    private sealed record Start(double X, double Y, bool Water, double Rank);
    private sealed record Ravine(double X, double Y, double Reach, Piece[] Pieces);
    private readonly record struct Spot(double Lit, double OutX, double OutY, double Here, double Across);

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

    // Where a place lies before the warp.
    private (double X, double Y) Straight(double x, double y)
    {
        if (!recipe.Warped) return (x, y);
        // More than this would fold the land over itself.
        double bend = Math.Min(recipe.Bend, 0.25 * recipe.BendSize), fold = Math.Min(recipe.Folds, 0.3 * recipe.FoldSize), ragged = recipe.Ragged;
        return (x + bend * Wave(x, y, recipe.BendSize, 1) + fold * Wave(x, y, recipe.FoldSize, 3) + ragged * Wave(x, y, 620, 5),
                y + bend * Wave(x, y, recipe.BendSize, 2) + fold * Wave(x, y, recipe.FoldSize, 4) + ragged * Wave(x, y, 620, 6));
    }

    // What the large map says about a place. Lit is 1 on the crest of a range, 0 about at its foot and less than 0 on the plain. Out is
    // the way down. Here tells whether this part of the line has a range at all.
    private Spot Look(double x, double y)
    {
        const double e = 20;
        double n = Wave(x, y, recipe.Spacing, 20), gx = (Wave(x + e, y, recipe.Spacing, 20) - n) / e, gy = (Wave(x, y + e, recipe.Spacing, 20) - n) / e;
        double g = Math.Sqrt(gx * gx + gy * gy) + 1e-12, away = Math.Abs(n) / Math.Max(g, 0.35 / recipe.Spacing), side = n < 0 ? -1 : 1;
        double here = Lines.Step(-0.16, 0.16, Wave(x, y, 0.8 * recipe.Spacing, 21) + 1.4 * (recipe.Share - 0.5));
        double wide = recipe.Width * (0.25 + 0.75 * here) * (1 + 0.35 * Wave(x, y, 3800, 23));
        return new(Math.Max(-2, 1 - away / wide), side * gx / g, side * gy / g, here, wide);
    }

    private static (double X, double Y) Turned(double x, double y, double turns)
    {
        var (c, s) = Lines.Way(turns);
        return (x * c - y * s, x * s + y * c);
    }

    // Waves whose ridges are 1 and beds -1, which run along the slope. Down is the direction of the slope. Every cell has waves of its
    // own around a random middle, and neighbours blend. Side tells which way the closest ridge lies.
    private (double Ridge, double Side) Stripes(double x, double y, double size, (double X, double Y) down, uint k)
    {
        double u = x / size, v = y / size, left = Math.Floor(u), low = Math.Floor(v), a = 0, d = 0;
        uint own = Noise.Mix(unchecked(key + k));
        for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++)
        {
            uint luck = Noise.Mix(unchecked(Noise.Mix(own ^ (uint)(long)(left + i)) + (uint)(long)(low + j)));
            double px = u - left - i - 0.2 - 0.6 * (luck & 0xffff) / 65536, py = v - low - j - 0.2 - 0.6 * (luck >> 16) / 65536;
            double w = 1 - (px * px + py * py) / 1.44;
            if (w <= 0) continue;
            var (c, s) = Lines.Way(py * down.X - px * down.Y);
            (a, d) = (a + s * w * w, d + c * w * w);
        }
        double all = Math.Sqrt(a * a + d * d);
        double full = Math.Min(1, 2 * all) / Math.Max(all, 1e-6);
        return (d * full, a * full);
    }

    // The land without ravines, before the warp.
    private double Land(double x, double y, in Spot at)
    {
        if (at.Here <= 0 || at.Lit < -0.35) return 0;
        double s1 = 0, s2 = 0, s3 = 0, crest = 1 - Lines.Step(0.7, 1, at.Lit);
        if (recipe.Ridged && crest > 0)
        {
            // The way down leans to one side or the other, so that side ridges do not stand like the legs of a centipede.
            var down = Turned(at.OutX, at.OutY, 0.12 * Wave(x, y, 4200, 24));
            (s1, double a1) = Stripes(x, y, recipe.RidgeSize, down, 30);
            // Smaller ones turn towards the beds of the larger ones, so they branch.
            (s2, double a2) = Stripes(x, y, recipe.RidgeSize * 0.43, Leaning(down, -0.9 * a1), 31);
            (s3, _) = Stripes(x, y, recipe.RidgeSize * 0.19, Leaning(down, -0.8 * (a1 + a2)), 32);
            (s1, s2, s3) = (recipe.Ridges * crest * s1, recipe.Ridges * recipe.Branches * crest * s2, recipe.Ridges * recipe.Branches * crest * s3);
        }
        // Side ridges reach out and beds reach in, which makes the foot uneven.
        double shape = (at.Lit + 0.2 * s1 + 0.08 * s2 - 0.12) * at.Here * (0.72 + 0.28 * Wave(x, y, 1500, 22));
        double calm = Lines.Step(0, 0.25, shape) * (1 - 0.5 * Lines.Step(0.4, 0.7, at.Lit));
        double h = recipe.Height * (1.12 * shape + calm * (0.13 * s1 + 0.085 * s2 + 0.035 * s3) - 0.01);
        const double foot = 12;
        if (h <= -foot) return 0;
        // Runs out into the plain without an edge.
        h = h < foot ? (h + foot) * (h + foot) / (4 * foot) : h;
        if (recipe.Rough)
        {
            double rough = 0, weight = 1, size = 420;
            for (uint k = 0; k < 3; k++, weight *= 0.5, size *= 0.5) rough += weight * (0.35 - Math.Abs(Wave(x, y, size, 40 + k)));
            h += recipe.Roughness * rough * Lines.Step(0, 350, h);
        }
        return Math.Min(recipe.Highest, Math.Max(0, h));

        static (double X, double Y) Leaning((double X, double Y) down, double much)
        {
            double x = down.X - down.Y * much, y = down.Y + down.X * much, l = Math.Sqrt(x * x + y * y);
            return (x / l, y / l);
        }
    }

    private Luck LuckOf(long i, long j, uint k) => new(Noise.Mix(unchecked(Noise.Mix(key ^ k ^ (uint)i) + (uint)j)));

    // Every cell tries a few places. Each slides along the slope to the height where its ravine begins, unless that is too far.
    private Start? Begin(long i, long j)
    {
        if (!recipe.Watered && !recipe.Cracked) return null;
        var luck = LuckOf(i, j, 0x428a2f98u);
        double rank = luck.Next(), high = luck.Next();
        for (int n = 0; n < 4; n++)
            if (Slide((i + luck.Next()) * recipe.Between, (j + luck.Next()) * recipe.Between, rank, high) is { } start) return start;
        return null;
    }

    private Start? Slide(double x, double y, double rank, double high)
    {
        double ox = x, oy = y;
        bool water = recipe.Watered && (!recipe.Cracked || Wave(x, y, recipe.Region, 60) > 0);
        double wanted = water ? Math.Min(0.92, recipe.Climb * (0.8 + 0.45 * high)) : 0.18 + 0.3 * high;
        for (int k = 0; k < 8; k++)
        {
            var at = Look(x, y);
            if (at.Here < 0.2 || at.Lit <= -1.5) return null;
            double move = (at.Lit - wanted) * at.Across;
            (x, y) = (x + move * at.OutX, y + move * at.OutY);
            if ((x - ox) * (x - ox) + (y - oy) * (y - oy) > 0.5 * recipe.Between * recipe.Between) return null;
            if (Math.Abs(move) < 5) return new(x, y, water, rank);
        }
        return null;
    }

    private Ravine? Carve(long i, long j)
    {
        if (Starts.Get(i, j) is not { } start) return null;
        double apart = 0.75 * recipe.Between;
        for (long b = j - 2; b <= j + 2; b++)
        for (long a = i - 2; a <= i + 2; a++)
            if (Starts.Get(a, b) is { } other && other.Rank > start.Rank && (other.X - start.X) * (other.X - start.X) + (other.Y - start.Y) * (other.Y - start.Y) < apart * apart) return null;
        var luck = LuckOf(i, j, 0x71374491u);
        List<Piece> pieces = [];
        if (start.Water) Water(start, ref luck, pieces); else Crack(start, ref luck, pieces);
        if (pieces.Count == 0) return null;
        double reach = 0;
        foreach (var p in pieces) reach = Math.Max(reach, Math.Max(Away(p.Ax, p.Ay), Away(p.Bx, p.By)));
        return new(start.X, start.Y, reach, [.. pieces]);

        double Away(double x, double y) => Math.Sqrt((x - start.X) * (x - start.X) + (y - start.Y) * (y - start.Y));
    }

    // Follows the slope from a place. Turns is the angle to the way down at the start, which fades by Straighten for every pace.
    // It stops after so many metres, or where stop says so.
    private List<(double X, double Y, double Land, double Lit)> Walk(double x, double y, double turns, double straighten, double length, Func<double, double, bool>? stop, double weave)
    {
        List<(double, double, double, double)> way = [];
        for (int k = 0; k <= length / Pace; k++)
        {
            var at = Look(x, y);
            double land = Land(x, y, at);
            way.Add((x, y, land, at.Lit));
            if (stop?.Invoke(at.Lit, land) == true) break;
            var (dx, dy) = Turned(at.OutX, at.OutY, turns + weave * recipe.Winding * (0.3 * Wave(x, y, 900, 26) + 0.12 * Wave(x, y, 330, 27)));
            (x, y, turns) = (x + dx * Pace, y + dy * Pace, turns * straighten);
        }
        return way;
    }

    // Water runs from the start down to the plain. Floors never rise on the way down.
    private void Water(Start start, ref Luck luck, List<Piece> pieces)
    {
        double size = luck.Between(0.7, 1.2), lowest = 1;
        int plain = 0;
        // The way down ends on the plain, or in a valley between two ranges, which is no place for a delta.
        var way = Walk(start.X, start.Y, 0, 1, 0.6 * Far, (lit, land) =>
        {
            plain = land < 0.5 ? plain + 1 : 0;
            bool back = lit > lowest + 0.02;
            lowest = Math.Min(lowest, lit);
            return plain == 2 || back;
        }, 1);
        int last = way.Count - 1;
        if (plain < 2 || last < 8) return;
        // Short ones carried less water.
        size *= Math.Min(1, 0.5 + last * Pace / 3000);
        var (floors, wides) = Bed(way, last, size, 0, recipe.WaterFloor / 2 * size);
        // Side ravines come down to the floor of the large one, so they always meet it.
        for (int n = 0; n < 6; n++)
        {
            double chance = luck.Next(), where = luck.Between(0.2, 0.75), turn = luck.Between(0.11, 0.18) * (n % 2 == 0 ? 1 : -1), length = luck.Between(400, 1100), part = luck.Between(0.4, 0.7);
            if (chance * 6 >= recipe.SideRavines) continue;
            int from = (int)(where * last);
            // Up the slope and to the side. A walk upwards is one downwards that turned half around.
            var up = Walk(way[from].X, way[from].Y, 0.5 + turn, 1, length, (lit, _) => lit > 0.93, 0.6);
            if (up.Count < 5) continue;
            up.Reverse();
            var (f, w) = Bed(up, up.Count - 1, size * part, floors[from], Math.Min(wides[from], recipe.WaterFloor / 2 * size * part));
            Join(Kind.Water, up, f, w, pieces);
        }
        Join(Kind.Water, way, floors, wides, pieces);
        if (recipe.Delta < Pace) return;
        var (ex, ey, _, _) = way[last];
        var (bx, by, _, _) = way[last - 2];
        double l = Math.Sqrt((ex - bx) * (ex - bx) + (ey - by) * (ey - by));
        // Away from the mountain, whatever the last bend did.
        var end = Look(ex, ey);
        double fx = (ex - bx) / l + 1.5 * end.OutX, fy = (ey - by) / l + 1.5 * end.OutY, fl = Math.Sqrt(fx * fx + fy * fy);
        Fan(ex, ey, fx / fl, fy / fl, recipe.Delta * size, wides[last], 0, ref luck, pieces);
    }

    // The floor and half the width along a way down. The land beside it is the slope, so it is cut to a depth below that.
    private (double[] Floors, double[] Wides) Bed(List<(double X, double Y, double Land, double Lit)> way, int last, double size, double least, double wide)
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
            if (depth > 0 && Land(nx, ny, Look(nx, ny)) > 1) return;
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
        int far = 0;
        // Ends where the next mountain begins.
        var way = Walk(start.X, start.Y, slant, 1, length, (lit, land) => { if (land < 1) far = 1; return far == 1 && land > 6; }, 1);
        int last = way.Count - 1;
        if (far == 0 || last < 12) return;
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
        far = 0;
        var branch = Walk(way[from].X, way[from].Y, slant + aside, 1, length * part, (_, land) => { if (land < 1) far = 1; return far == 1 && land > 6; }, 1);
        if (branch.Count < 6) return;
        double[] f = new double[branch.Count], w = new double[branch.Count];
        for (int k = 0; k < branch.Count; k++)
        {
            double left = Lines.Step(0, 0.7, 1 - k / (branch.Count - 1.0));
            (f[k], w[k]) = (Math.Min(floors[from] * left, branch[k].Land), wides[from] * (0.2 + 0.6 * left));
        }
        Join(Kind.Crack, branch, f, w, pieces);
    }

    private static void Join(Kind kind, List<(double X, double Y, double Land, double Lit)> way, double[] floors, double[] wides, List<Piece> pieces)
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

    // How far from its middle a piece changes the land, before the warp.
    private double Beside(in Piece p) => Squeeze * (1.6 * Math.Max(p.WideA, p.WideB) + 1.6 * recipe.Edges + (p.Kind == Kind.Delta ? p.Banks : Walls(p.Kind) + (p.Kind == Kind.Crack ? 1.5 * recipe.CrackDepth * 1.2 : 0)));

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

    private Piece[] Near((double X, double Y) straight) => Squares.Get((long)Math.Floor(straight.X / Square), (long)Math.Floor(straight.Y / Square))!;

    // What the ravines do to a place, and how much silt a delta left there from 0 to 1.
    private Cuts Cut(double x, double y, (double X, double Y) straight, double land, out double silt)
    {
        var cuts = new Cuts(recipe.CrackSides);
        silt = 0;
        var near = Near(straight);
        if (near.Length == 0) return cuts;
        // How the warp stretches the land here. Ravines measure real metres, or it would make some twice as wide as others.
        var (ex, ey) = Straight(x + 4, y);
        var (nx, ny) = Straight(x, y + 4);
        double xx = (ex - straight.X) / 4, xy = (ey - straight.Y) / 4, yx = (nx - straight.X) / 4, yy = (ny - straight.Y) / 4;
        double edge = recipe.Edges * (Wave(x, y, 230, 50) + 0.5 * Wave(x, y, 100, 51)), uneven = 1 + 0.5 * Wave(x, y, 420, 52);
        foreach (var p in near)
        {
            double d = Lines.Distance(straight.X, straight.Y, p.Ax, p.Ay, p.Bx, p.By, out double t);
            if (d > Beside(p)) continue;
            double real = d;
            if (d > 1e-6)
            {
                double ux = (straight.X - p.Ax - t * (p.Bx - p.Ax)) / d, uy = (straight.Y - p.Ay - t * (p.By - p.Ay)) / d;
                double a = xx * ux + xy * uy, b = yx * ux + yy * uy;
                real = d / Math.Min(Squeeze, Math.Max(0.4, Math.Sqrt(a * a + b * b)));
            }
            double sides = p.Kind == Kind.Water ? recipe.WaterSides : recipe.CrackSides;
            if (p.Kind != Kind.Delta && Downhill(p, straight, d, 0.6 * sides / 100, ref t, out double shifted)) real *= shifted / d;
            double wide = p.WideA + (p.WideB - p.WideA) * t, deep = land - p.FloorA - (p.FloorB - p.FloorA) * t;
            // Narrow parts have quiet edges, or they would break into pieces.
            double away = real - wide * uneven + edge * Math.Min(1, wide / 12);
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
    private bool Downhill(in Piece p, (double X, double Y) at, double d, double wall, ref double t, out double shifted)
    {
        double dx = p.Bx - p.Ax, dy = p.By - p.Ay, length = Math.Sqrt(dx * dx + dy * dy), fall = (p.FloorA - p.FloorB) / length;
        shifted = d;
        if (fall <= 0 || d < 1e-6) return false;
        double along = ((at.X - p.Ax) * dx + (at.Y - p.Ay) * dy) / length, across = Math.Abs((at.X - p.Ax) * dy - (at.Y - p.Ay) * dx) / length;
        fall = Math.Min(fall, 0.85 * wall);
        t = Math.Min(1, Math.Max(0, (along + across * fall / Math.Sqrt(wall * wall - fall * fall)) / length));
        shifted = Math.Sqrt(across * across + (along - t * length) * (along - t * length));
        return true;
    }

    private double Land((double X, double Y) straight) => Land(straight.X, straight.Y, Look(straight.X, straight.Y));

    // The warp can stretch what lies around a place to about three times its size.
    public bool Torn(double x, double y, double radius)
    {
        var (sx, sy) = Straight(x, y);
        double wide = 3 * radius;
        for (long b = (long)Math.Floor((sy - wide) / Square); b <= (long)Math.Floor((sy + wide) / Square); b++)
        for (long a = (long)Math.Floor((sx - wide) / Square); a <= (long)Math.Floor((sx + wide) / Square); a++)
            foreach (var p in Squares.Get(a, b)!)
                if (Lines.Distance(sx, sy, p.Ax, p.Ay, p.Bx, p.By, out _) < Beside(p) + wide) return true;
        return false;
    }

    public double Height(double x, double y)
    {
        var straight = Straight(x, y);
        double land = Land(straight);
        return land - Cut(x, y, straight, land, out _).Fall;
    }

    public double Wild(double x, double y)
    {
        var straight = Straight(x, y);
        if (recipe.Growth == 0 || Near(straight).Length == 0) return 0;
        // Silt is bare.
        double grown = Cut(x, y, straight, Land(straight), out double silt).Overgrown(Wave(x, y, 45, 53));
        return recipe.Growth * grown * (1 - Lines.Step(0, 0.5, silt));
    }

    public double Silt(double x, double y)
    {
        var straight = Straight(x, y);
        if (Near(straight).Length == 0) return 0;
        Cut(x, y, straight, Land(straight), out double silt);
        return silt;
    }

    public double TreeLine(LandShape shape, double x, double y) => recipe.GrowthLine * shape.HeightShare;

    public double Bareness(LandShape shape, double x, double y, double height, double slope)
    {
        double share = Math.Max(0, height) / recipe.GrowthLine / shape.HeightShare;
        return slope / (recipe.GrowthSlope * shape.SlopeShare) + share * share;
    }

    // The closest ravine, or the closest range if there are none. The warp hardly changes over a short way, so a few steps find where
    // it moved a place to.
    public (double X, double Y)? Sight(double x, double y)
    {
        double size = recipe.Between;
        long i = (long)Math.Floor(x / size), j = (long)Math.Floor(y / size);
        for (long ring = 0; ring * size < 40000; ring++)
        for (long b = -ring; b <= ring; b++)
        for (long a = -ring; a <= ring; a += Math.Abs(b) == ring ? 1 : Math.Max(1, 2 * ring))
        {
            if (Ravines.Get(i + a, j + b) is { } r) return Bent(r.Pieces.Average(p => p.Ax), r.Pieces.Average(p => p.Ay));
            double px = (i + a) * size, py = (j + b) * size;
            if (!recipe.Watered && !recipe.Cracked && Look(px, py) is { Here: > 0.6, Lit: > 0.5 }) return Bent(px, py);
        }
        return null;

        (double X, double Y) Bent(double wantedX, double wantedY)
        {
            var (px, py) = (wantedX, wantedY);
            for (int k = 0; k < 12; k++)
            {
                var (sx, sy) = Straight(px, py);
                (px, py) = (px + 0.7 * (wantedX - sx), py + 0.7 * (wantedY - sy));
            }
            return (px, py);
        }
    }
}
