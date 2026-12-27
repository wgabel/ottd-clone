namespace Transport.World;

// How high the mountains of a world are. Chosen once for the whole world.
public enum Mountains { Flat, Low, Medium, Tall }

// Remembers the latest answers to save time. A new one replaces an old one in the same slot, so it never grows. Any thread
// may use it, because an entry never changes once it is there.
internal sealed class Memory<T>(int size, Func<long, long, T?> make) where T : class
{
    private sealed record Entry(long I, long J, T? Value);
    private readonly Entry?[] slots = new Entry?[size];

    public T? Get(long i, long j)
    {
        ref var slot = ref slots[Noise.Mix(unchecked(Noise.Mix((uint)i) + (uint)j)) % (uint)slots.Length];
        var entry = Volatile.Read(ref slot);
        if (entry == null || entry.I != i || entry.J != j) Volatile.Write(ref slot, entry = new(i, j, make(i, j)));
        return entry.Value;
    }
}

// Everything that shapes the land besides the seed. Land is rock when it is higher than RockHeight metres or steeper than
// RockSlope percent.
public readonly record struct LandShape(Mountains Mountains, int RockHeight = LandShape.DefaultRockHeight, int RockSlope = LandShape.DefaultRockSlope, Lakes Lakes = Lakes.None, CraterAmount Craters = CraterAmount.None, HillAmount Hills = HillAmount.None)
{
    // 58% is 30 degrees.
    public const int DefaultRockHeight = 40, DefaultRockSlope = 58;
    internal double Scale => Mountains switch { Mountains.Low => 0.55, Mountains.Medium => 1, Mountains.Tall => 1.6, _ => 0 };
}

// A way to make land, with its numbers.
public abstract record LandRecipe
{
    // No land rises above this many metres, for medium height.
    internal abstract double Highest { get; }
    // What all heights are multiplied with. Land with 0 is flat.
    internal virtual double Scale(LandShape shape) => shape.Scale;
    internal abstract ILandShapes Shapes(uint seed);
    // Height in metres that ash is measured by, for medium height.
    internal virtual double Ashen => Highest;
    // Whether green climbs mountains that are rock in the game.
    public virtual bool Green => false;
}

// Height of any place in metres, for medium height.
internal interface ILandShapes
{
    double Height(double x, double y);
    // How bare land is at a height in metres that rises so many percent. Rock begins at 1.
    double Bareness(LandShape shape, double x, double y, double height, double slope) => Math.Max(height / shape.RockHeight, slope / shape.RockSlope);
    // Height in metres where the last trees stand, or 0 if height does not matter to them.
    double TreeLine(LandShape shape, double x, double y) => 0;
    RockMix Rocks(double x, double y) => default;
}

// Bare reaches 1 where rock begins and passes it inside. Clients draw the same border.
// On a lake the height is that of the water.
public readonly record struct LandPoint(double Height, double Bare, bool Water = false)
{
    public bool Rock => Bare > 1;
    // Nobody can build elsewhere and nothing grows there.
    public bool Usable => !Rock && !Water;
}

// Height of the land, before anybody builds. It is a formula of the seed and the place. Nothing is saved.
//
// The land consists of triangles between corners that stand every 8 m. Corner heights are whole millimetres. The rules and
// every picture read the same triangles, so rock is exactly where it is drawn. Any thread may ask.
public sealed class Relief
{
    public const int Cell = 8;
    // Corners are computed in small squares and kept only to save time.
    private const int Side = 8, Row = Side + 1;
    private sealed record Piece(int[] Heights, double[] Bare);
    private readonly Memory<Piece> pieces;
    private readonly ILandShapes shapes;
    private readonly CraterShapes? craters;
    private readonly HillShapes? hills;
    private readonly LandShape shape;
    private readonly double scale;
    private readonly Func<double, double, bool> plain;

    // Only the workshop passes a recipe.
    public Relief(uint seed, LandShape shape, LandRecipe? recipe = null)
    {
        Recipe = recipe ?? MountainRecipe.Game;
        (this.shape, scale, shapes) = (shape, Recipe.Scale(shape), Recipe.Shapes(seed));
        Water = new(seed, shape);
        craters = shapes as CraterShapes;
        bool mountains = craters == null && scale > 0;
        plain = (x, y) => !mountains || WorldMaps.Mountains.At(seed, x, y) < 0.6;
        if (recipe == null && shape.Hills != HillAmount.None) hills = new(seed, shape.Hills, Water, mountains);
        if (recipe == null && shape.Craters != CraterAmount.None) craters = new(seed, CraterRecipe.Of(shape.Craters), Free);

        // How much of a crater is left at a place, from 0 to 1. Mountains and lakes take precedence, so craters run out before the land rises
        // and before the shore.
        double Free(double x, double y)
        {
            double free = mountains ? Math.Clamp((0.58 - WorldMaps.Mountains.At(seed, x, y)) / 0.14, 0, 1) : 1;
            return free == 0 || Water.IsDry ? free : Math.Min(free, Math.Clamp((-0.04 - Water.At(x, y)) / 0.07, 0, 1));
        }
        pieces = new(IsFlat ? 1 : 1 << 14, Make);
    }

    public LandRecipe Recipe { get; }
    // Height in metres up to which mountains are green, or 0 if they are rock as in the game.
    public double TreeLine(double x, double y) => Recipe.Green ? shapes.TreeLine(shape, x, y) : 0;
    public RockMix Rocks(double x, double y) => shapes.Rocks(x, y);
    // Height in metres that ash is measured by.
    public int Ashen => (int)Math.Ceiling(Recipe.Ashen * scale);
    public Water Water { get; }
    // Whether no place is higher than another. There can still be lakes.
    public bool IsFlat => scale == 0 && craters == null && hills == null;
    // Whether every place is the same open plain.
    public bool IsEmpty => IsFlat && Water.IsDry;
    // No land rises above this many metres.
    public int Highest => (int)Math.Ceiling(Math.Max(Recipe.Highest * scale, (craters?.Recipe.Highest ?? 0) + (hills == null ? 0 : HillShapes.Highest)));
    // No land lies below this many metres. Only craters go below the plain.
    public int Lowest => (int)Math.Floor(craters?.Recipe.Lowest ?? 0);
    // Whether what rises or falls here is a crater and no mountain or hill.
    public bool Cratered(double x, double y) => craters != null && plain(x, y) && (hills == null || craters.Height(x, y) != 0);
    // What craters did to a place, from 0 to 1. Only a look. Dents are small craters that are painted and not a part of the land.
    public double Scorch(double x, double y) => Cover(x, y).Burnt;
    public (double Burnt, double Grown) Cover(double x, double y) => craters?.Cover(x, y) ?? default;
    public double Dent(double x, double y) => craters?.Dent(x, y) ?? 0;
    public double DentChance(double x, double y) => craters?.DentChance(x, y) ?? 0;
    public uint DentKey => craters?.DentKey ?? 0;

    public LandPoint At(double x, double y)
    {
        var land = Raised(x, y);
        return land.Height == 0 && Water.At(x, y) > 0 ? land with { Water = true } : land;
    }

    private LandPoint Raised(double x, double y)
    {
        if (IsFlat) return default;
        double a = Math.Floor(x / Cell), b = Math.Floor(y / Cell), u = x / Cell - a, v = y / Cell - b;
        long i = (long)a, j = (long)b;
        var (piece, k) = Find(i, j);
        double Mix(double p00, double p10, double p01, double p11, bool rising) =>
            rising ? u > v ? p00 + (p10 - p00) * u + (p11 - p10) * v : p00 + (p11 - p01) * u + (p01 - p00) * v
                   : u + v < 1 ? p00 + (p10 - p00) * u + (p01 - p00) * v : p11 + (p01 - p11) * (1 - u) + (p10 - p11) * (1 - v);
        int[] h = piece.Heights;
        double[] r = piece.Bare;
        bool cut = Rising(h[k], h[k + 1], h[k + Row], h[k + Row + 1]);
        return new(Mix(h[k], h[k + 1], h[k + Row], h[k + Row + 1], cut) / 1000, Mix(r[k], r[k + 1], r[k + Row], r[k + Row + 1], cut));
    }

    public long HeightMm(double x, double y) => (long)Math.Round(At(x, y).Height * 1000);

    // One corner of the triangles, at (i * Cell, j * Cell). It does not tell about water.
    public LandPoint Corner(long i, long j)
    {
        if (IsFlat) return default;
        var (piece, k) = Find(i, j);
        return new(piece.Heights[k] / 1000d, piece.Bare[k]);
    }

    // Height of one corner without its neighbours, for clients that show few of them. The same as that of Corner.
    public double Alone(long i, long j) => IsFlat ? 0 : Millimetres(i, j) / 1000d;
    private int Millimetres(long i, long j)
    {
        double x = i * (double)Cell, y = j * (double)Cell, h = craters?.Height(x, y) ?? 0;
        // Craters and mountains never share a place. Craters are cut into hills, and at the foot of a mountain the higher one counts.
        double hill = hills?.Height(x, y) ?? 0;
        h = h != 0 || craters == shapes || scale == 0 ? h + hill : Math.Max(hill, shapes.Height(x, y) * scale);
        return (int)Math.Round(h * 1000);
    }

    // How bare land of a height in metres is that rises by so much on every metre.
    public double Bareness(double x, double y, double height, double dx, double dy) => shapes.Bareness(shape, x, y, height, Math.Sqrt(dx * dx + dy * dy) * 100);

    // Each square is cut along the higher diagonal, so the cut follows ridges. Rising means from its lower left corner.
    public static bool Rising(double p00, double p10, double p01, double p11) => p00 + p11 > p10 + p01;

    private (Piece, int) Find(long i, long j)
    {
        long a = i >> 3, b = j >> 3;
        return (pieces.Get(a, b)!, (int)(j - b * Side) * Row + (int)(i - a * Side));
    }

    private Piece Make(long a, long b)
    {
        long left = a * Side, low = b * Side;
        // One more corner on every side tells how steep the border is.
        const int wide = Row + 2;
        var all = new int[wide * wide];
        for (int j = 0; j < wide; j++)
        for (int i = 0; i < wide; i++)
            all[j * wide + i] = Millimetres(left + i - 1, low + j - 1);
        var heights = new int[Row * Row];
        var bare = new double[Row * Row];
        for (int j = 0; j < Row; j++)
        for (int i = 0; i < Row; i++)
        {
            int at = (j + 1) * wide + i + 1, k = j * Row + i;
            double dx = (all[at + 1] - all[at - 1]) / (2000d * Cell), dy = (all[at + wide] - all[at - wide]) / (2000d * Cell);
            heights[k] = all[at];
            bare[k] = Bareness((left + i) * (double)Cell, (low + j) * (double)Cell, all[at] / 1000d, dx, dy);
        }
        return new(heights, bare);
    }
}

// Shapes of the mountains in metres, for medium height, with the numbers of a recipe. The main map tells how deep inside a mountain region a place is and
// the sublayers choose what stands there. Uses only arithmetic that gives the same result on every machine.
internal sealed class MountainShapes : ILandShapes
{
    private readonly MountainRecipe recipe;
    private readonly uint seed, key;
    private readonly Memory<Summit> peakMemory, cragMemory;

    // How many squares away a summit can stand and still reach a place.
    private readonly int cragReach, peakReach;

    public MountainShapes(uint seed, MountainRecipe recipe)
    {
        this.recipe = recipe;
        // How far the highest summit reaches between two of its flattest sides, with room for its place in its square. Summits
        // of the game stay lower, so two squares are enough for it and searching farther changes nothing.
        int Reach(double height, double slope, double spacing) => recipe == MountainRecipe.Game ? 2 : (int)Math.Ceiling(height * 1.8 / slope / spacing + 0.85);
        cragReach = Reach(1.3 * 1.17 * recipe.CragHeight, 0.95 * recipe.CragSteepness, recipe.CragSpacing);
        peakReach = Reach(1.3 * recipe.PeakHeight, 0.72 * recipe.PeakSteepness, recipe.PeakSpacing);
        (this.seed, key) = (seed, Noise.Mix(unchecked(seed + 0x5bd1e995u)));
        peakMemory = new(peakReach > 2 ? 1 << 14 : 1 << 10, (i, j) => Raise(i, j, recipe.PeakSpacing, true));
        cragMemory = new(cragReach > 2 ? 1 << 14 : 1 << 12, (i, j) => Raise(i, j, recipe.CragSpacing, false));
    }

    private static double Clamp(double v) => Math.Min(1, Math.Max(0, v));
    private static double Step(double from, double to, double v)
    {
        double t = Clamp((v - from) / (to - from));
        return t * t * (3 - 2 * t);
    }
    // Powers of 0.75, 1.125 and 1.25 without Math.Pow, which may differ between machines.
    private static double Root4(double v) => Math.Sqrt(Math.Sqrt(v));
    private double Wave(double x, double y, double size, uint k) => Noise.Smooth(unchecked(key + k), x / size, y / size);
    private double Chance(long i, long j, uint k) =>
        Noise.Mix(unchecked(Noise.Mix(Noise.Mix(key + k * 7919) ^ (uint)i) + (uint)j)) / 4294967296.0;

    // How much mountain the region allows, from 0 on the plain to 1 deep inside. It grows slowly.
    private double Lift(double x, double y)
    {
        if (!recipe.Regions) return 1;
        double t = Clamp((WorldMaps.Mountains.At(seed, x, y, recipe.RegionSize) - recipe.Plain) / (0.39 * ((1 - recipe.Plain) / (1 - 0.6))));
        return t * t * (1.5 - 0.5 * t);
    }

    // The kinds follow each other on one map, so neighbours blend. In order they are table land, hills, crags and ranges.
    private readonly record struct Kinds(double Table, double Hill, double Crag, double Range);
    private Kinds KindsAt(double x, double y)
    {
        if (!recipe.Kinds) return new(0.5, 0, 0.5, 0.5);
        double k = WorldMaps.MountainKind.At(seed, x, y, recipe.KindSize), crag = Step(0.44, 0.56, k) * (1 - Step(0.7, 0.82, k)), range = Step(0.68, 0.84, k);
        return new(1 - Step(0.1, 0.19, k), 1 - crag - range, crag, range);
    }

    // Lowers the land into valleys and passes.
    private double Gap(double x, double y) =>
        recipe.Valleys ? recipe.ValleyFloor + (1.17 - recipe.ValleyFloor) * Step(0.12, 0.78, WorldMaps.MountainGaps.At(seed, x, y, recipe.ValleySize)) : 1;

    // Two shapes run into each other instead of cutting each other off. Low land blends less, so nothing rises on the plain.
    private double Join(double a, double b, double k)
    {
        k = recipe.Blending ? k * recipe.Blend : 0;
        k = Math.Min(k, Math.Max(a, b) * 0.7) + 1e-6;
        double h = Math.Max(k - Math.Abs(a - b), 0) / k;
        return Math.Max(a, b) + h * h * k * 0.25;
    }

    public double Height(double x, double y)
    {
        double lift = Lift(x, y);
        if (lift <= 0) return 0;
        var kinds = KindsAt(x, y);
        double g = lift * Gap(x, y), root = Math.Sqrt(g);

        double h = recipe.Regions ? recipe.Swell * g : 0;
        if (recipe.Hills)
        {
            double size = recipe.HillSize, a = x + Wave(x, y, 130, 73) * 40, b = y + Wave(x, y, 130, 74) * 40;
            double knoll = Math.Max(0, Wave(a, b, size, 71) + 0.2);
            h = h + recipe.HillHeight * Math.Sqrt(g * root) * knoll * Math.Sqrt(Root4(knoll)) + 17 * root * Math.Max(0, Wave(a, b, 70 * (size / 165), 72) + 0.1);
        }
        h *= kinds.Hill + 0.75 * kinds.Crag + 0.65 * kinds.Range;
        if (recipe.Ranges && kinds.Range > 0)
        {
            double c = x + Wave(x, y, 170, 81) * 70, d = y + Wave(x, y, 170, 82) * 70;
            double size = recipe.RangeSize, sharp = recipe.RangeSharpness;
            double r = 1 - Math.Min(1, Math.Abs(Wave(c, d, size, 83)) * sharp), q = 1 - Math.Min(1, Math.Abs(Wave(c, d, 125 * (size / 330), 84)) * 2.5);
            h = Join(h, kinds.Range * g * (26 + recipe.RangeHeight * r * r + recipe.RangeSides * q * (0.3 + r)), 16);
        }
        if (recipe.Crags) h = Join(h, Highest(x + Wave(x, y, 48, 61) * 13, y + Wave(x, y, 48, 62) * 13, false), 14);
        if (recipe.Peaks) h = Join(h, Highest(x + Wave(x, y, 95, 68) * 34, y + Wave(x, y, 95, 69) * 34, true), 26);
        h = Broken(h, x, y, Clamp(kinds.Crag + kinds.Range + Step(45, 90, h)));
        if (recipe.Terraces && kinds.Table > 0)
        {
            double step = recipe.TerraceHeight, q = h / step + 0.25 + Wave(x, y, 30, 92) * 0.1, f = Math.Floor(q);
            h += (step * (f + Step(0, 0.3, q - f) * 0.92 + 0.08 * (q - f)) - 6 - h) * kinds.Table * Step(14, 34, h);
        }
        return Math.Max(0, h);
    }

    // Gullies run down the faces and uneven ledges break them.
    private double Broken(double h, double x, double y, double much)
    {
        if (h < 5) return h;
        double rise = Math.Min(1, (h - 5) / 45) * much, a = x + Wave(x, y, 60, 63) * 30, b = y + Wave(x, y, 60, 64) * 30;
        if (recipe.Grooves)
        {
            double depth = recipe.GrooveDepth, size = recipe.GrooveSize;
            h -= rise * (depth * Math.Abs(Wave(a, b, size, 65)) + depth * (9 / 24d) * Math.Abs(Wave(a, b, 19 * (size / 46), 66)));
        }
        if (!recipe.Ledges) return Math.Max(4, h);
        double step = recipe.LedgeHeight, q = h / step + Wave(x, y, 80, 67) * 1.6, u = q - Math.Floor(q);
        return Math.Max(4, h + step * (Step(0.12, 0.62, u) - u) * recipe.LedgeStrength * rise);
    }

    // Summits with flat sides. Each stands where the maps allow it and the land is the highest of them at every place.
    // Crags are small and stand close together. Peaks are single mountains of any kind of land.
    private readonly record struct Face(double X, double Y, double Slope, double Start);
    private sealed record Summit(double X, double Y, double Height, Face[] Faces);

    private double Highest(double x, double y, bool peaks)
    {
        double cell = peaks ? recipe.PeakSpacing : recipe.CragSpacing, best = 0;
        int reach = peaks ? peakReach : cragReach;
        long ci = (long)Math.Floor(x / cell), cj = (long)Math.Floor(y / cell);
        for (long i = ci - reach; i <= ci + reach; i++)
        for (long j = cj - reach; j <= cj + reach; j++)
        {
            var summit = peaks ? peakMemory.Get(i, j) : cragMemory.Get(i, j);
            if (summit == null || summit.Height <= best) continue;
            double dx = x - summit.X, dy = y - summit.Y, drop = 0;
            foreach (var f in summit.Faces) drop = Math.Max(drop, (dx * f.X + dy * f.Y - f.Start) * f.Slope);
            best = Math.Max(best, summit.Height - drop);
        }
        return best;
    }

    private Summit? Raise(long i, long j, double cell, bool peaks)
    {
        double R(uint k) => Chance(i, j, (peaks ? 200u : 100u) + k);
        double x = (i + 0.15 + 0.7 * R(1)) * cell, y = (j + 0.15 + 0.7 * R(2)) * cell, lift = Lift(x, y);
        if (lift <= 0) return null;
        double height = lift * Root4(lift) * (0.6 + 0.7 * R(3)) *
            (peaks ? recipe.PeakHeight * Step(recipe.PeakRarity, recipe.PeakRarity + (0.9 - 0.64), WorldMaps.MountainPeaks.At(seed, x, y)) : recipe.CragHeight * Gap(x, y) * KindsAt(x, y).Crag);
        if (height < 5) return null;
        double turn = R(5), steep = peaks ? recipe.PeakSteepness : recipe.CragSteepness;
        if (peaks && R(6) < recipe.PeakRidged)
        {
            // Short sharp ridges, steep on both sides. The crest falls slowly towards its ends.
            var (c, d) = Direction(turn);
            double length = 45 + 75 * R(7);
            return new(x, y, height, [new(-d, c, (1.15 + 0.7 * R(20)) * steep, 0), new(d, -c, (1.15 + 0.7 * R(21)) * steep, 0),
                new(c, d, 0.16 + 0.2 * R(8), 0), new(-c, -d, 0.16 + 0.2 * R(9), 0),
                new(c, d, (0.8 + 0.4 * R(22)) * steep, length), new(-c, -d, (0.8 + 0.4 * R(23)) * steep, length)]);
        }
        var faces = new Face[(peaks ? recipe.PeakSides : 5) + (int)(R(4) * 3)];
        for (uint k = 0; k < faces.Length; k++)
        {
            var (c, d) = Direction(turn + (k + R(10 + k) * 0.55) / faces.Length);
            faces[k] = new(c, d, (peaks ? 0.72 + 0.53 * R(20 + k) : 0.95 + 1.15 * R(20 + k)) * steep, R(30 + k) * (peaks ? 0.05 : 0.13) * cell);
        }
        return new(x, y, height, faces);
    }

    // Unit vector for a share of a full turn. Close to even and free of sines, which may differ between machines.
    private static (double X, double Y) Direction(double turn)
    {
        double quarter = (turn - Math.Floor(turn)) * 4, side = Math.Floor(quarter), t = quarter - side;
        double c = (1 - t * t) / (1 + t * t), d = 2 * t / (1 + t * t);
        return (int)side switch { 0 => (c, d), 1 => (-d, c), 2 => (-c, -d), _ => (d, -c) };
    }
}
