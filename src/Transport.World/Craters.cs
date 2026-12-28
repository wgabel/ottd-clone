namespace Transport.World;

// How many craters the land has. Chosen once for the whole world.
public enum CraterAmount { None, Few, Medium, Many }

// Numbers of craters, in metres unless they say otherwise. The owner chose the usual ones in the workshop on 2026-12-26. All craters
// follow one recipe: a bowl, a raised rim and thrown-out earth around it. The steps are in the order in which CraterShapes
// takes them, and each can be left out.
public sealed record CraterRecipe : LandRecipe
{
    public static readonly CraterRecipe Usual = new();
    // Few worlds have half as many craters of any size and many have half as many more.
    public static CraterRecipe Of(CraterAmount amount)
    {
        double much = amount switch { CraterAmount.None => 0, CraterAmount.Few => 0.5, CraterAmount.Many => 1.5, _ => 1 };
        return Usual with { Amount = Usual.Amount * much, DentAmount = Usual.DentAmount * much };
    }

    // Amount is the usual chance that a place for a crater has one. Every size has places of its own, and small ones have more.
    public bool Impacts { get; init; } = true;
    public double Amount { get; init; } = 0.33;
    public double Smallest { get; init; } = 65;
    public double Largest { get; init; } = 400;
    // Share of the width. Large craters have less.
    public double Depth { get; init; } = 0.16;

    // Where the heavy fighting was. A higher number brings craters closer together there and leaves fewer elsewhere. The
    // amount stays about the same.
    public bool Battlefields { get; init; } = true;
    public int Clustering { get; init; } = 6;

    // Large craters have a level floor. Share of the way from the middle to the rim, for the largest ones.
    public bool Floors { get; init; } = true;
    public double FloorSize { get; init; } = 0.52;

    // Share of the width.
    public bool Rims { get; init; } = true;
    public double RimHeight { get; init; } = 0.05;

    // How far thrown-out earth reaches from the middle, 1 for the rim. It is a third as thick as the rim is high.
    public bool Thrown { get; init; } = true;
    public double Spread { get; init; } = 3;

    public bool Uneven { get; init; } = true;
    public double Unevenness { get; init; } = 0.26;

    // Usual age, 0 for fresh and 1 for very old. Old craters are shallow, with a low round rim. Without this step all are fresh.
    public bool Ages { get; init; } = true;
    public double Age { get; init; } = 0.6;

    // Small craters of 4 to 36 m, only a look. They are painted on the ground, because the land is too coarse for them. The number is the
    // usual chance that a place for one has one, and they lie on the same battlefields.
    public bool Dents { get; init; } = true;
    public double DentAmount { get; init; } = 0.16;

    // Hollows collect water, so more grows in craters that are no longer fresh.
    public bool Overgrown { get; init; } = true;
    public double Growth { get; init; } = 1;

    // Burnt earth without plants in fresh craters.
    public bool Burnt { get; init; } = true;
    public double Scorch { get; init; } = 0;

    // Ravines that lead out of large craters. Games have none yet. Only the tear workshop sets them.
    public RavineRecipe? Ravines { get; init; }

    private double Top => 0.055 * Largest + (Rims ? 2.2 * RimHeight * Largest : 0);
    internal override double Highest => 2 * Top;
    internal override double Lowest => -1.5 * Depth * Largest - (Ravines is { Carved: true } r ? r.Deeper : 0);
    // They do not depend on the mountains of a world.
    internal override double Scale(LandShape shape) => 1;
    internal override ILandShapes Shapes(uint seed) => new CraterShapes(seed, this);
}

// One crater. Order decides which of two is newer. Base is the height of the older land in its middle, once somebody asked.
internal sealed record Crater(double X, double Y, double Width, double Age, uint Key)
{
    public double Reach { get; init; }
    public double? Base;
    public bool OlderThan(Crater other) => Age != other.Age ? Age > other.Age : Key < other.Key;
}

// Height of the plain with craters. It is a formula of the seed and the place. A crater reads only older ones, so every place
// can be calculated alone. Uses only arithmetic that gives the same result on every machine.
internal sealed class CraterShapes : ILandShapes
{
    private const int Tile = 64;
    // The radius changes by this share at most.
    private const double Bend = 0.3;
    private readonly CraterRecipe recipe;
    private readonly Func<double, double, double>? free;
    public CraterRecipe Recipe => recipe;
    private readonly uint seed, key;
    // Craters are chosen for squares of several sizes. A square belongs to one doubling of the width.
    private readonly (double From, double To, double Square, Memory<Crater> Known)[] levels;
    // Craters that reach a small square, oldest first.
    private readonly Memory<Crater[]> near;
    private readonly double spread, unevenness;
    private readonly CraterRavines? ravines;

    // Free tells how much of a crater is left at a place, from 0 in lakes and mountains to 1. Without it they lie everywhere.
    public CraterShapes(uint seed, CraterRecipe recipe, Func<double, double, double>? free = null)
    {
        this.free = free;
        (this.seed, this.recipe) = (seed, recipe);
        key = Noise.Mix(unchecked(seed + 0x6c8e9cf5u));
        // The rim needs some room too.
        spread = Math.Max(1.4, recipe.Thrown ? recipe.Spread : 0);
        unevenness = recipe.Uneven ? recipe.Unevenness : 0;
        var all = new List<(double, double, double, Memory<Crater>)>();
        for (double from = recipe.Smallest; from < recipe.Largest; from *= 2)
        {
            var (low, high, level) = (from, Math.Min(recipe.Largest, from * 2), (uint)all.Count);
            all.Add((low, high, high * 1.5, new(1 << 12, (i, j) => Choose(low, high, level, i, j))));
        }
        levels = [.. all];
        near = new(1 << 12, Around);
        if (recipe.Impacts && recipe.Ravines is { Carved: true } cut) ravines = new(cut, key, [.. levels.Select(l => (l.To, l.Square, l.Known))], Deep, recipe.Depth * Math.Max(0.5 * recipe.Largest, 130), recipe.Highest / 2);
    }

    private static double Step(double from, double to, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    // How much more often than usual craters are here.
    private double Fighting(double x, double y)
    {
        if (!recipe.Battlefields) return 1;
        // A map is spread evenly from 0 to 1, so the average of this factor is always 1.
        double v = WorldMaps.Impacts.At(seed, x, y), much = recipe.Clustering + 1;
        for (int n = 0; n < recipe.Clustering; n++) much *= v;
        return much;
    }

    private Crater? Choose(double low, double high, uint level, long i, long j)
    {
        uint own = Noise.Mix(unchecked(Noise.Mix(Noise.Mix(key + level) ^ (uint)i) + (uint)j));
        double Random(uint k) => Noise.Mix(unchecked(own + k)) / 4294967296.0;
        double square = high * 1.5, x = (i + Random(1)) * square, y = (j + Random(2)) * square;
        // A last doubling that is cut short has fewer craters.
        double chance = recipe.Impacts ? recipe.Amount * (high - low) / low : 0;
        if (Random(3) >= chance * Fighting(x, y)) return null;
        double width = low + (high - low) * Random(4), age = recipe.Ages ? recipe.Age + (2 * Random(5) - 1) * Math.Min(recipe.Age, 1 - recipe.Age) : 0;
        return new(x, y, width, age, own) { Reach = width / 2 * spread * (1 + Bend * unevenness) };
    }

    private Crater[] Around(long a, long b)
    {
        double left = a * (double)Tile, low = b * (double)Tile;
        List<Crater> found = [];
        foreach (var (_, to, square, known) in levels)
        {
            double reach = to / 2 * spread * (1 + Bend * unevenness);
            for (long j = (long)Math.Floor((low - reach) / square); j * square <= low + Tile + reach; j++)
            for (long i = (long)Math.Floor((left - reach) / square); i * square <= left + Tile + reach; i++)
                if (known.Get(i, j) is { } c)
                {
                    double dx = Math.Max(0, Math.Max(left - c.X, c.X - left - Tile)), dy = Math.Max(0, Math.Max(low - c.Y, c.Y - low - Tile));
                    if (dx * dx + dy * dy < c.Reach * c.Reach) found.Add(c);
                }
        }
        found.Sort((p, q) => p.OlderThan(q) ? -1 : q.OlderThan(p) ? 1 : 0);
        return [.. found];
    }

    public double Height(double x, double y)
    {
        double h = Land(x, y, null);
        if (ravines != null) h = Math.Max(recipe.Lowest, h - Lines.Fall(h - ravines.Bed(x, y, Under), Lines.Round));
        return h == 0 || free == null ? h : h * free(x, y);
    }

    // How deep the middle of a crater lies below the older land, without its lumps.
    private double Deep(Crater c) => recipe.Depth * c.Width * (1 - 0.5 * Step(80, 250, c.Width)) * (1 - 0.65 * c.Age);
    // Height of the older land in the middle of a crater.
    private double Under(Crater c) => c.Base ??= Land(c.X, c.Y, c);

    // How thick plants grow in a ravine.
    public double Wild(double x, double y)
    {
        if (ravines == null || recipe.Ravines!.Growth == 0) return 0;
        double bed = ravines.Bed(x, y, Under), below = bed == double.MaxValue ? 0 : Lines.Fall(Land(x, y, null) - bed, Lines.Round);
        return below == 0 ? 0 : recipe.Ravines.Growth * Lines.Overgrown(below, Noise.Smooth(key ^ 0x59f111f1u, x / 45, y / 45)) * (free?.Invoke(x, y) ?? 1);
    }
    public bool Torn(double x, double y, double radius) => ravines?.Torn(x, y, radius) == true;
    public (double X, double Y)? Sight(double x, double y) => ravines?.Sight(x, y);

    // The land before a crater was there, or as it is now.
    private double Land(double x, double y, Crater? before)
    {
        double h = 0;
        foreach (var c in near.Get((long)Math.Floor(x / Tile), (long)Math.Floor(y / Tile))!)
        {
            if (before != null && !c.OlderThan(before)) break;
            double t = Distance(c, x, y);
            if (t < spread) h = Carve(c, x, y, t, h);
        }
        return Math.Min(recipe.Highest, Math.Max(recipe.Lowest, h));
    }

    // From the middle, with 1 at the rim. The rim is no circle.
    private double Distance(Crater c, double x, double y)
    {
        double dx = x - c.X, dy = y - c.Y, away = dx * dx + dy * dy;
        if (away >= c.Reach * c.Reach) return spread;
        double radius = c.Width / 2;
        if (unevenness > 0)
        {
            // Large bends with smaller bites out of the edge. Those of small craters would be finer than the land.
            double u = dx / radius, v = dy / radius, bites = Step(25, 60, radius);
            double bend = Noise.Smooth(c.Key, u * 1.3, v * 1.3) + bites * (0.55 * Noise.Smooth(c.Key ^ 0x51edu, u * 3.4, v * 3.4) + 0.3 * Noise.Smooth(c.Key ^ 0x2c3bu, u * 7, v * 7));
            radius *= 1 + Bend * unevenness * Math.Min(1, Math.Max(-1, bend));
        }
        return Math.Sqrt(away) / radius;
    }

    private double Carve(Crater c, double x, double y, double t, double h)
    {
        double big = Step(80, 250, c.Width), deep = Deep(c);
        double high = recipe.Rims ? recipe.RimHeight * c.Width * (1 - 0.8 * c.Age) : 0;
        // Lumps of earth, about a fifth as wide as the crater.
        double lump = unevenness > 0 ? unevenness * Noise.Smooth(c.Key ^ 0x9e37u, (x - c.X) / c.Width * 5, (y - c.Y) / c.Width * 5) : 0;
        // All around, the rim is high in some places and gone in others, and some walls slid down farther than others.
        double away = Math.Max(1e-6, Math.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y))), ex = (x - c.X) / away, ey = (y - c.Y) / away;
        double broken = unevenness > 0 ? unevenness * Noise.Smooth(c.Key ^ 0x77a1u, ex * 1.9, ey * 1.9) : 0, slid = unevenness > 0 ? unevenness * Noise.Smooth(c.Key ^ 0x3f0du, ex * 2.6, ey * 2.6) : 0;
        double far = Math.Max(0, t - 1), rim = high * Math.Min(2, Math.Max(0, 1 + 2.2 * broken + 0.4 * lump)) * Square(Math.Max(0, 1 - far / 0.4));
        if (recipe.Thrown) rim += Math.Max(0, 0.013 * c.Width * (1 - 0.7 * c.Age) * (1 + 1.6 * lump)) * Square(Math.Max(0, 1 - far / (spread - 1)));
        // The floor lies below the older land in the middle, and the rim follows the older land around it.
        double old = Under(c), inner = 1 - Step(0.5, 1.2, t), level = old * inner + h * (1 - inner);
        if (t >= 1) return level + rim;
        double floor = recipe.Floors ? Math.Max(0, recipe.FloorSize * big * (1 + slid)) : 0, s = Math.Max(0, (t - floor) / (1 - floor));
        // Walls end sharply at a fresh rim and run gently into an old one. Slides leave steps and heaps on them.
        double wall = 0.5 * s * (1 + s) * (1 + c.Age * (1 - s)) + 4 * s * (1 - s) * (0.28 * slid + 0.3 * lump);
        return level + (deep + rim) * wall - deep * (1 - 0.12 * lump * (1 - s));
    }

    private static double Square(double v) => v * v;

    // Whether a place is burnt or overgrown, both from 0 to 1.
    public (double Burnt, double Grown) Cover(double x, double y)
    {
        double burnt = 0, grown = 0;
        foreach (var c in near.Get((long)Math.Floor(x / Tile), (long)Math.Floor(y / Tile))!)
        {
            double t = Distance(c, x, y);
            if (t >= spread) continue;
            // A new crater buries what lies in and close around it. Grass comes back at half of the age.
            double fresh = Math.Max(0, 1 - 2 * c.Age), old = Step(0.3, 0.6, c.Age), share = t < 1 ? 1 : Square(1 - (t - 1) / (spread - 1)), kept = Step(0.9, 1.4, t);
            burnt = Math.Max(burnt * kept, fresh * share);
            // In the hollow and over the rim, so that the ring stays visible in a forest.
            grown = Math.Max(grown * kept, old * (1 - Step(1.15, 1.5, t)));
        }
        double room = free == null || burnt + grown == 0 ? 1 : free(x, y);
        return (recipe.Burnt ? Math.Min(1, burnt * recipe.Scorch) * room : 0, recipe.Overgrown ? Math.Min(1, grown * recipe.Growth) * room : 0);
    }

    // Random numbers of small craters. The shader draws them with the same whole numbers.
    public uint DentKey => key ^ 0x1b56c4e9u;
    public double DentChance(double x, double y)
    {
        double chance = recipe.Dents ? Math.Min(0.5, recipe.DentAmount * Fighting(x, y)) : 0;
        // Small ones would look painted on the trees of a ravine.
        if (chance > 0 && ravines != null && Wild(x, y) > 0) return 0;
        return chance == 0 || free == null ? chance : chance * free(x, y);
    }

    // How deep a place lies in a small crater, 1 in the middle and 0 outside. Three sizes have squares of their own, and
    // a crater never leaves its square.
    public double Dent(double x, double y)
    {
        if (!recipe.Dents) return 0;
        double deep = 0;
        for (uint level = 0; level < 3; level++)
        {
            double square = 14 << (int)level, i = Math.Floor(x / square), j = Math.Floor(y / square);
            uint own = Noise.Mix(unchecked(Noise.Mix(Noise.Mix(DentKey + level) ^ (uint)(long)i) + (uint)(long)j));
            double Random(uint k) => (Noise.Mix(unchecked(own + k)) & 0xffff) / 65536.0;
            double radius = square * (0.15 + 0.17 * Random(1)), room = square - 2 * radius, cx = i * square + radius + room * Random(2), cy = j * square + radius + room * Random(3);
            double dx = x - cx, dy = y - cy, t = Math.Sqrt(dx * dx + dy * dy) / radius;
            if (t < 1 && Random(4) < DentChance(cx, cy)) deep = Math.Max(deep, 1 - t);
        }
        return deep;
    }
}
