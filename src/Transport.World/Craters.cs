namespace Transport.World;

// Numbers of craters on the plain, in metres unless they say otherwise. Only the crater workshop uses them so far. All craters
// follow one recipe: a bowl, a raised rim and thrown-out earth around it. The steps are in the order in which CraterShapes
// takes them, and each can be left out.
public sealed record CraterRecipe : LandRecipe
{
    public static readonly CraterRecipe Usual = new();

    // Amount is the usual chance that a place for a crater has one. Every size has places of its own, and small ones have more.
    public bool Impacts { get; init; } = true;
    public double Amount { get; init; } = 0.16;
    public double Smallest { get; init; } = 40;
    public double Largest { get; init; } = 300;
    // Share of the width. Large craters have less.
    public double Depth { get; init; } = 0.2;

    // Where the heavy fighting was. A higher number brings craters closer together there and leaves fewer elsewhere. The
    // amount stays about the same.
    public bool Battlefields { get; init; } = true;
    public int Clustering { get; init; } = 4;

    // Large craters have a level floor. Share of the way from the middle to the rim, for the largest ones.
    public bool Floors { get; init; } = true;
    public double FloorSize { get; init; } = 0.5;

    // Share of the width.
    public bool Rims { get; init; } = true;
    public double RimHeight { get; init; } = 0.04;

    // How far thrown-out earth reaches from the middle, 1 for the rim. It is a third as thick as the rim is high.
    public bool Thrown { get; init; } = true;
    public double Spread { get; init; } = 2.2;

    public bool Uneven { get; init; } = true;
    public double Unevenness { get; init; } = 0.5;

    // Usual age, 0 for fresh and 1 for very old. Old craters are shallow, with a low round rim. Without this step all are fresh.
    public bool Ages { get; init; } = true;
    public double Age { get; init; } = 0.5;

    // Burnt earth without plants in fresh craters.
    public bool Burnt { get; init; } = true;
    public double Scorch { get; init; } = 1;

    private double Top => 0.055 * Largest + (Rims ? 1.4 * RimHeight * Largest : 0);
    internal override double Highest => 2 * Top;
    internal override double Lowest => -1.5 * Depth * Largest;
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
    private readonly uint seed, key;
    // Craters are chosen for squares of several sizes. A square belongs to one doubling of the width.
    private readonly (double From, double To, double Square, Memory<Crater> Known)[] levels;
    // Craters that reach a small square, oldest first.
    private readonly Memory<Crater[]> near;
    private readonly double spread, unevenness;

    public CraterShapes(uint seed, CraterRecipe recipe)
    {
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
    }

    private static double Step(double from, double to, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    private Crater? Choose(double low, double high, uint level, long i, long j)
    {
        uint own = Noise.Mix(unchecked(Noise.Mix(Noise.Mix(key + level) ^ (uint)i) + (uint)j));
        double Random(uint k) => Noise.Mix(unchecked(own + k)) / 4294967296.0;
        double square = high * 1.5, x = (i + Random(1)) * square, y = (j + Random(2)) * square;
        // A last doubling that is cut short has fewer craters.
        double chance = recipe.Impacts ? recipe.Amount * (high - low) / low : 0;
        if (recipe.Battlefields)
        {
            // A map is spread evenly from 0 to 1, so the average of this factor is always 1.
            double v = WorldMaps.Impacts.At(seed, x, y), much = 1;
            for (int n = 0; n < recipe.Clustering; n++) much *= v;
            chance *= much * (recipe.Clustering + 1);
        }
        if (Random(3) >= chance) return null;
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

    public double Height(double x, double y) => Land(x, y, null);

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
        if (unevenness > 0) radius *= 1 + Bend * unevenness * Noise.Smooth(c.Key, dx / radius * 1.3, dy / radius * 1.3);
        return Math.Sqrt(away) / radius;
    }

    private double Carve(Crater c, double x, double y, double t, double h)
    {
        double big = Step(80, 250, c.Width), deep = recipe.Depth * c.Width * (1 - 0.5 * big) * (1 - 0.65 * c.Age);
        double high = recipe.Rims ? recipe.RimHeight * c.Width * (1 - 0.8 * c.Age) : 0;
        // Lumps of earth, about a fifth as wide as the crater.
        double lump = unevenness > 0 ? unevenness * Noise.Smooth(c.Key ^ 0x9e37u, (x - c.X) / c.Width * 5, (y - c.Y) / c.Width * 5) : 0;
        double far = Math.Max(0, t - 1), rim = high * (1 + 0.4 * lump) * Square(Math.Max(0, 1 - far / 0.4));
        if (recipe.Thrown) rim += Math.Max(0, 0.013 * c.Width * (1 - 0.7 * c.Age) * (1 + 1.6 * lump)) * Square(Math.Max(0, 1 - far / (spread - 1)));
        // The floor lies below the older land in the middle, and the rim follows the older land around it.
        double old = c.Base ??= Land(c.X, c.Y, c), inner = 1 - Step(0.5, 1.2, t), level = old * inner + h * (1 - inner);
        if (t >= 1) return level + rim;
        double floor = recipe.Floors ? recipe.FloorSize * big : 0, s = Math.Max(0, (t - floor) / (1 - floor));
        // Walls end sharply at a fresh rim and run gently into an old one.
        double wall = s * s * (1 + c.Age * (2 - 2 * s));
        return level + (deep + rim) * wall - deep * (1 - 0.12 * lump * (1 - s));
    }

    private static double Square(double v) => v * v;

    // How burnt a place is, from 0 to 1.
    public double Scorch(double x, double y)
    {
        if (!recipe.Burnt) return 0;
        double burnt = 0;
        foreach (var c in near.Get((long)Math.Floor(x / Tile), (long)Math.Floor(y / Tile))!)
        {
            double t = Distance(c, x, y);
            if (t >= spread) continue;
            // A new crater buries what lies in and close around it. Grass comes back at half of the age.
            double fresh = Math.Max(0, 1 - 2 * c.Age) * recipe.Scorch, share = t < 1 ? 1 : Square(1 - (t - 1) / (spread - 1));
            burnt = Math.Max(burnt * Step(0.9, 1.2, t), fresh * share);
        }
        return Math.Min(1, burnt);
    }
}
