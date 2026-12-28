namespace Transport.World;

// Numbers of a long mountain range with tears in it, in metres unless they say otherwise. Only the tear workshop makes such land. No
// game has it. Peaks stand in a row, crests run down from every peak, and tears between them aim at the same peak and end
// on the way up. One warp bends all of it together. The steps are in the order in which TornShapes takes them.
public sealed record TornRecipe : LandRecipe
{
    // From the first peak to the last, usually. Ranges differ by a quarter.
    public double Length { get; init; } = 7500;
    public double Height { get; init; } = 900;
    public double PeakDistance { get; init; } = 1500;
    // Usual slope of the sides of a crest in percent.
    public double Slope { get; init; } = 62;
    // How far the crest sinks between two peaks, as a share of its height.
    public double Passes { get; init; } = 0.25;

    // Domain warping. Bend moves the land to the side by about so many metres at most, in shapes of the given size.
    public bool Warped { get; init; } = true;
    public double Bend { get; init; } = 1900;
    public double BendSize { get; init; } = 4600;
    public double Ragged { get; init; } = 130;

    public bool Rough { get; init; } = true;
    public double Roughness { get; init; } = 60;

    // Amount is the chance that there is a tear between two crests. Into is the share of the way from the foot to the peak that tears
    // climb, and Beyond how far they reach into the plain, compared with the length of a crest. Forks is a chance.
    public bool Tears { get; init; } = true;
    public double Amount { get; init; } = 0.6;
    public double Into { get; init; } = 0.5;
    public double Beyond { get; init; } = 0.3;
    public double Forks { get; init; } = 0.35;
    // How uneven the edges are, in metres.
    public double Edges { get; init; } = 26;

    // The first so many tears of a range have no visible bottom. All others are ravines.
    public bool Bottomless { get; init; } = true;
    public int Chasms { get; init; } = 2;
    public double ChasmWidth { get; init; } = 240;
    public double ChasmDepth { get; init; } = 260;

    // Sides rise by so many percent on average, and by almost twice as many at the top. Too steep land is rock, where nothing grows.
    public bool Ravines { get; init; } = true;
    public double RavineDepth { get; init; } = 60;
    public double RavineFloor { get; init; } = 70;
    public double RavineSides { get; init; } = 60;
    public double Growth { get; init; } = 1;

    // Trees end at this height, and land steeper than this many percent is rock, sooner high up.
    public double GrowthLine { get; init; } = 450;
    public double GrowthSlope { get; init; } = 85;

    internal override double Highest => Height * 1.1 + (Rough ? Roughness : 0);
    internal override double Ashen => Height;
    // The ground sags before it breaks off, which takes a few metres more.
    internal override double Lowest => Tears ? -Math.Max(Bottomless ? ChasmDepth : 0, Ravines ? RavineDepth : 0) - 10 : 0;
    // The workshop shows it at full height in a world without other mountains.
    internal override double Scale(LandShape shape) => 1;
    internal override ILandShapes Shapes(uint seed) => new TornShapes(seed, this);
}

// Random numbers from 0 to 1, one after the other.
internal struct Luck(uint key)
{
    private uint taken;
    public double Next() => Noise.Mix(unchecked(key + ++taken)) / 4294967296.0;
    public double Between(double from, double to) => from + (to - from) * Next();
}

internal static class Lines
{
    // How far a place is from a line between two points, and where along it the closest point is, from 0 to 1.
    public static double Distance(double x, double y, double ax, double ay, double bx, double by, out double along)
    {
        double dx = bx - ax, dy = by - ay, u = x - ax, v = y - ay;
        along = Math.Min(1, Math.Max(0, (u * dx + v * dy) / Math.Max(dx * dx + dy * dy, 1e-9)));
        (u, v) = (u - along * dx, v - along * dy);
        return Math.Sqrt(u * u + v * v);
    }

    public static double Step(double from, double to, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    // A direction from a number of turns.
    public static (double X, double Y) Way(double turns)
    {
        double x = Sine(turns + 0.25), y = Sine(turns), l = Math.Sqrt(x * x + y * y);
        return (x / l, y / l);
    }

    // Close to the sine. Math.Sin may differ between machines.
    private static double Sine(double turns)
    {
        double t = turns - Math.Floor(turns + 0.5), s = 8 * t - 16 * t * Math.Abs(t);
        return s + 0.225 * (s * Math.Abs(s) - s);
    }
}

// What the ravines at one place do to the land. They have the edges of craters: a low raised rim, and walls that are steepest right below it.
internal struct Cuts(double sides)
{
    // The rim is so high compared with the depth, and slopes away over so many times the depth.
    private const double Rim = 0.1, Away = 1.5;
    private double inside = double.MinValue, outside = 0, grown = 0;

    // How far from its floor a ravine of a depth changes the land. Sides is the usual rise of the walls in percent.
    public static double Reach(double deep, double sides) => deep * (100 / sides + Away);

    // Away is the distance to the floor, and deep how far the floor lies below the land here.
    public void Add(double deep, double away)
    {
        if (deep <= 0) return;
        double wide = deep * 100 / sides, rim = Rim * deep, s = Math.Max(0, away) / wide;
        if (s < 1)
        {
            inside = Math.Max(inside, deep - (deep + rim) * s * (0.3 + 0.7 * s));
            grown = Math.Max(grown, (1 - s) * Lines.Step(0.5, 5, deep));
            return;
        }
        double left = Math.Max(0, 1 - (away - wide) / (Away * deep));
        outside = Math.Min(outside, -rim * left * left);
    }

    // How many metres the land falls, or rises if less than 0. No rim stands in another ravine.
    public readonly double Fall => inside > double.MinValue ? inside : outside;
    // How thick plants grow, from 0 to 1. They fill the bottom and leave the upper walls bare. Uneven is about from -1 to 1.
    public readonly double Overgrown(double uneven) => grown == 0 ? 0 : Lines.Step(0.3, 0.6, grown + 0.15 * uneven);
}

// Height of the land with ranges. It is a formula of the seed and the place and uses only arithmetic that gives the same result
// on every machine.
internal sealed class TornShapes(uint seed, TornRecipe recipe) : ILandShapes
{
    // One range stands in every square of this size. The limits of the sliders keep a range within the squares around its own.
    private const double Square = 12000;
    // Walls of a chasm fall within so many metres, a few squares of the land. Before them the ground sags by Lip over Sag metres.
    private const double Wall = 30, Sag = 36, Lip = 6;

    // From the peak at A down to the foot at B, or between two peaks.
    private readonly record struct Crest(double Ax, double Ay, double Bx, double By, double HeightA, double HeightB, bool Spur);
    // From its far end at A to its end on the mountain at B. A fork begins at B, on the side of another tear.
    private readonly record struct Tear(double Ax, double Ay, double Bx, double By, double Size, bool Chasm, bool Fork);
    private sealed record Range(double X, double Y, double Reach, Crest[] Crests, Tear[] Tears);

    private readonly uint key = Noise.Mix(unchecked(seed + 0x7137449bu));
    private Memory<Range>? known;
    private Memory<Range> Known => known ??= new(1 << 8, Raise);

    private double Wave(double x, double y, double size, uint k) => Noise.Smooth(unchecked(key + k), x / size, y / size);

    // Where a place lies before the warp. Everything of a range is a straight line there.
    private (double X, double Y) Straight(double x, double y)
    {
        if (!recipe.Warped) return (x, y);
        // More than this would fold the land over itself.
        double bend = Math.Min(recipe.Bend, 0.42 * recipe.BendSize);
        return (x + bend * Wave(x, y, recipe.BendSize, 1) + recipe.Ragged * Wave(x, y, 640, 2) + 0.4 * recipe.Ragged * Wave(x, y, 270, 3),
                y + bend * Wave(x, y, recipe.BendSize, 4) + recipe.Ragged * Wave(x, y, 640, 5) + 0.4 * recipe.Ragged * Wave(x, y, 270, 6));
    }

    private Range Raise(long i, long j)
    {
        var luck = new Luck(Noise.Mix(unchecked(Noise.Mix(key ^ (uint)i) + (uint)j)));
        double x = (i + luck.Between(0.3, 0.7)) * Square, y = (j + luck.Between(0.3, 0.7)) * Square, length = recipe.Length * luck.Between(0.75, 1.25), reach = 0;
        var (ax, ay) = Lines.Way(luck.Next());
        int peaks = (int)Math.Min(14, Math.Max(2, Math.Round(length / recipe.PeakDistance)));
        List<Crest> crests = [];
        List<(Tear Tear, double Rank)> tears = [];
        (double X, double Y, double Height)? before = null;
        for (int k = 0; k < peaks; k++)
        {
            // The highest peaks stand in the middle.
            double at = 2.0 * k / (peaks - 1) - 1, height = recipe.Height * (0.45 + 0.55 * (1 - at * at)) * luck.Between(0.7, 1);
            bool first = k == 0, last = k == peaks - 1;
            double u = at * length / 2 + (first || last ? 0 : luck.Between(-0.2, 0.2) * recipe.PeakDistance), v = luck.Between(-0.08, 0.08) * recipe.PeakDistance;
            double px = x + u * ax - v * ay, py = y + u * ay + v * ax;
            if (before is { } b) crests.Add(new(b.X, b.Y, px, py, b.Height, height, false));
            before = (px, py, height);

            // Crests fan out to both sides, and around the ends of the range.
            for (int side = -1; side <= 1; side += 2)
            {
                double from = last ? 0.02 : 0.17, to = first ? 0.48 : 0.33;
                int count = first || last ? 5 : 3;
                double gap = (to - from) / (count - 1);
                for (int n = 0; n < count; n++)
                {
                    double full = height * 100 / (0.66 * recipe.Slope);
                    var (sx, sy) = Turned(from + n * gap + luck.Between(-0.12, 0.12) * gap);
                    double down = full * luck.Between(0.85, 1.1);
                    crests.Add(new(px, py, px + sx * down, py + sy * down, height, 0, true));
                    // Every number is taken in any case, so that moving a slider never deals new ones to the rest of the range.
                    double chance = luck.Next(), lean = luck.Between(-0.2, 0.2), far = luck.Between(0.2, 1.8), near = luck.Between(0.6, 1.15), rank = luck.Next(), size = luck.Between(0.6, 1.1);
                    double fork = luck.Next(), where = luck.Between(0.25, 0.5), aside = luck.Between(0.06, 0.11) * (luck.Next() < 0.5 ? -1 : 1), part = luck.Between(0.3, 0.5);
                    if (n == count - 1 || chance >= recipe.Amount) continue;
                    double way = from + (n + 0.5 + lean) * gap;
                    var (tx, ty) = Turned(way);
                    double outer = full * Math.Min(1.6, 1 + recipe.Beyond * far), inner = full * Math.Min(0.95, Math.Max(0.15, 1 - recipe.Into * near));
                    tears.Add((new(px + tx * outer, py + ty * outer, px + tx * inner, py + ty * inner, size, false, false), rank));
                    if (fork >= recipe.Forks) continue;
                    double start = outer + (inner - outer) * where, away = (outer - inner) * part;
                    var (fx, fy) = Turned(way + aside);
                    double qx = px + tx * start, qy = py + ty * start;
                    // Straight after its own tear, so both become the same kind.
                    tears.Add((new(qx + fx * away, qy + fy * away, qx, qy, size * 0.65, false, true), rank));
                }

                (double X, double Y) Turned(double turns)
                {
                    var (c, s) = Lines.Way(turns);
                    s *= side;
                    return (c * ax - s * ay, c * ay + s * ax);
                }
            }
        }
        var ranks = tears.Where(t => !t.Tear.Fork).Select(t => t.Rank).Order().Take(recipe.Bottomless ? recipe.Chasms : 0).ToHashSet();
        foreach (var c in crests) reach = Math.Max(reach, Math.Max(Away(c.Ax, c.Ay), Away(c.Bx, c.By)));
        foreach (var (t, _) in tears) reach = Math.Max(reach, Away(t.Ax, t.Ay));
        // The side of the highest crest and the widest tear need room as well.
        reach += Math.Max(recipe.Height * 100 / recipe.Slope + 200, Widest);
        return new(x, y, reach, [.. crests], [.. tears.Select(t => t.Tear with { Chasm = ranks.Contains(t.Rank) }).Where(t => t.Chasm || recipe.Ravines)]);

        double Away(double px, double py) => Math.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
    }

    // The higher of two heights, with a round valley between them.
    private static double Join(double a, double b)
    {
        const double round = 45;
        double near = Math.Max(0, round - Math.Abs(a - b)) / round;
        return Math.Max(a, b) + near * near * round / 4;
    }

    // The land without tears. Straight is the place before the warp.
    private double Land(double x, double y, (double X, double Y) straight)
    {
        const double nothing = -1e6;
        double h = nothing, slope = recipe.Slope / 100;
        long i = (long)Math.Floor(straight.X / Square), j = (long)Math.Floor(straight.Y / Square);
        for (long b = j - 1; b <= j + 1; b++)
        for (long a = i - 1; a <= i + 1; a++)
        {
            var range = Known.Get(a, b)!;
            if (!Within(range, straight)) continue;
            foreach (var c in range.Crests)
            {
                double d = Lines.Distance(straight.X, straight.Y, c.Ax, c.Ay, c.Bx, c.By, out double t);
                // Spurs are steepest below the peak.
                double top = c.Spur ? c.HeightA * (1 - t) * (0.85 + 0.15 * (1 - t))
                    : (c.HeightA + (c.HeightB - c.HeightA) * t) * (1 - recipe.Passes * 4 * t * (1 - t));
                h = Join(h, top - d * slope * (c.Spur ? 1 - 0.3 * t : 1));
            }
        }
        const double foot = 40;
        if (h <= -foot) return 0;
        // Runs out into the plain without an edge.
        h = h < foot ? (h + foot) * (h + foot) / (4 * foot) : h;
        if (recipe.Rough)
        {
            double rough = 0, weight = 1, size = 520;
            for (uint k = 0; k < 3; k++, weight *= 0.5, size *= 0.5) rough += weight * (0.35 - Math.Abs(Wave(x, y, size, 20 + k)));
            h += recipe.Roughness * rough * Lines.Step(0, 350, h);
        }
        return Math.Min(recipe.Highest, Math.Max(0, h));
    }

    private static bool Within(Range r, (double X, double Y) p) => (p.X - r.X) * (p.X - r.X) + (p.Y - r.Y) * (p.Y - r.Y) < r.Reach * r.Reach;

    // How far from its middle a tear changes the land, before the warp.
    private double Widest => Math.Max(recipe.ChasmWidth * 0.55 + Sag, recipe.RavineFloor * 0.55 + Cuts.Reach(recipe.RavineDepth, recipe.RavineSides)) + 1.5 * recipe.Edges;

    // How many metres the land falls into a chasm at a place, what ravines do to it, and how far inside the edge of a chasm it is.
    private (double Chasm, Cuts Ravines, double Inside) Fall(double x, double y, (double X, double Y) straight)
    {
        double chasm = 0, within = double.MinValue, widest = Widest;
        var ravines = new Cuts(recipe.RavineSides);
        if (!recipe.Tears) return (0, ravines, within);
        double? edge = null;
        foreach (var t in Near(straight, widest))
        {
            double d = Lines.Distance(straight.X, straight.Y, t.Ax, t.Ay, t.Bx, t.By, out double along);
            // Several corners of the land long, or the edges would look like teeth.
            d += edge ??= recipe.Edges * (Wave(x, y, 230, 30) + 0.5 * Wave(x, y, 100, 31));
            // Narrow at both ends. A fork has its full size where it leaves the other tear.
            double size = t.Size * (t.Fork ? Lines.Step(0, 0.7, along) : Lines.Step(0, 0.3, along) * Lines.Step(0, 0.6, 1 - along)), much = Math.Min(1, 2 * size);
            if (t.Chasm)
            {
                // The ground sags before it breaks off.
                double inside = recipe.ChasmWidth / 2 * size - d, deep = recipe.ChasmDepth * much;
                chasm = Math.Max(chasm, deep * Lines.Step(0, Wall, inside) + Lip * much * Lines.Step(-Sag, 0, inside));
                within = Math.Max(within, Math.Min(inside, deep - 10));
            }
            else ravines.Add(recipe.RavineDepth * Math.Min(1, size), d - recipe.RavineFloor / 2 * size);
        }
        return (chasm, ravines, within);
    }

    // The tears that pass within so many metres.
    private IEnumerable<Tear> Near((double X, double Y) straight, double radius)
    {
        long i = (long)Math.Floor(straight.X / Square), j = (long)Math.Floor(straight.Y / Square);
        for (long b = j - 1; b <= j + 1; b++)
        for (long a = i - 1; a <= i + 1; a++)
        {
            var range = Known.Get(a, b)!;
            if (!Within(range, straight)) continue;
            foreach (var t in range.Tears)
                if (Lines.Distance(straight.X, straight.Y, t.Ax, t.Ay, t.Bx, t.By, out _) < radius) yield return t;
        }
    }

    // The warp can stretch what lies around a place to about twice its size.
    public bool Torn(double x, double y, double radius) => recipe.Tears && Near(Straight(x, y), Widest + 2 * radius).Any();

    public double Height(double x, double y)
    {
        var straight = Straight(x, y);
        var (chasm, ravines, _) = Fall(x, y, straight);
        double ravine = ravines.Fall;
        // The rim of a ravine ends at a chasm.
        return Land(x, y, straight) - (ravine > 0 ? Math.Max(chasm, ravine) : chasm + ravine * Math.Max(0, 1 - chasm / 10));
    }

    public double Dark(double x, double y) => Lines.Step(14, 75, Fall(x, y, Straight(x, y)).Chasm);

    public double Wild(double x, double y)
    {
        if (recipe.Growth == 0) return 0;
        var (chasm, ravines, _) = Fall(x, y, Straight(x, y));
        return chasm > 0 ? 0 : recipe.Growth * ravines.Overgrown(Wave(x, y, 45, 32));
    }

    public double TreeLine(LandShape shape, double x, double y) => recipe.GrowthLine * shape.HeightShare;

    // Nothing can be built in a chasm, whatever its shape.
    public double Bareness(LandShape shape, double x, double y, double height, double slope)
    {
        double share = Math.Max(0, height) / recipe.GrowthLine / shape.HeightShare, bare = slope / (recipe.GrowthSlope * shape.SlopeShare) + share * share;
        // Rock begins gradually at the edge, so that the border is a brushed line and does not follow the corners of the land.
        double inside = Fall(x, y, Straight(x, y)).Inside;
        return inside <= -8 || bare >= 1.4 ? bare : bare + (1.4 - bare) * Math.Min(1, (inside + 8) / 16);
    }

    // The middle of the closest range. The warp hardly changes over a short way, so a few steps find where it moved the middle to.
    public (double X, double Y)? Sight(double x, double y)
    {
        long i = (long)Math.Floor(x / Square), j = (long)Math.Floor(y / Square);
        Range? best = null;
        double least = double.MaxValue;
        for (long b = j - 1; b <= j + 1; b++)
        for (long a = i - 1; a <= i + 1; a++)
        {
            var r = Known.Get(a, b)!;
            double far = (r.X - x) * (r.X - x) + (r.Y - y) * (r.Y - y);
            if (far < least) (best, least) = (r, far);
        }
        (x, y) = (best!.X, best.Y);
        for (int k = 0; k < 8; k++)
        {
            var (sx, sy) = Straight(x, y);
            (x, y) = (x + best.X - sx, y + best.Y - sy);
        }
        return (x, y);
    }
}
