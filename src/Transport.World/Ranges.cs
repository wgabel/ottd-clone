namespace Transport.World;

// How much of the plain rises into gentle hills. Chosen once for the whole world.
public enum HillAmount { None, Few, Medium, Many }

// Mountains in long ranges, with the hills of the plain. The owner chose the numbers in the mountain workshop on 2026-12-29. Lengths are in metres, heights for medium height.
// Large maps give a base without details: ranges, foothills, gentle hills and volcanoes. Six layers of ravines are then cut into
// all of it. Each layer is half as large as the one before and runs down the slope that is left. Nothing simulates water.
public sealed record RangeRecipe : LandRecipe
{
    // The land of a game. Flat worlds have only the hills of the plain, which are as high with low and tall mountains.
    internal static RangeRecipe Of(LandShape shape)
    {
        var usual = new RangeRecipe();
        bool raised = shape.Mountains != Mountains.Flat;
        return usual with
        {
            Raised = raised, Ravines = raised, PlainHeight = shape.Hills == HillAmount.None ? 0 : raised ? usual.PlainHeight / shape.Scale : usual.PlainHeight,
            PlainCover = shape.Hills switch { HillAmount.Few => -0.2, HillAmount.Many => 0.35, _ => usual.PlainCover },
            SmallHeight = shape.Hills == HillAmount.None ? 0 : raised ? usual.SmallHeight / shape.Scale : usual.SmallHeight,
            SmallCover = shape.Hills switch { HillAmount.Few => 0, HillAmount.Many => 0.3, _ => usual.SmallCover },
            SmallGroups = shape.Hills switch { HillAmount.Few => -0.25, HillAmount.Many => 0.4, _ => usual.SmallGroups }
        };
    }

    // Whether there are mountains with their foothills.
    [System.Text.Json.Serialization.JsonIgnore] internal bool Raised { get; init; } = true;
    public double Height { get; init; } = 450;
    // From the crest to where the mountain has become its foot.
    public double Width { get; init; } = 600;
    // Larger numbers leave more room between ranges.
    public double Distance { get; init; } = 12750;
    // How much of the length of a range is missing, from 0 to 1. Gaps are passes.
    public double Gaps { get; init; } = 0.3;
    // How crooked the line of a range is, 0 for an even one.
    public double Jagged { get; init; } = 0.85;
    // Strength of a second, narrower set of ranges. It crosses the first one, which bunches mountains up.
    public double Knots { get; init; } = 0.3;
    // Share of the world with old mountains, which are lower and have shallow ravines.
    public double Old { get; init; } = 0.76;

    // Hills beside the mountains, fewer and lower farther out.
    public bool Foothills { get; init; } = true;
    public double FoothillHeight { get; init; } = 45;
    // How far they reach beyond the foot of a mountain.
    public double FoothillReach { get; init; } = 1500;
    // Wide hills on the plain, far from mountains.
    public double PlainHeight { get; init; } = 18;
    // Higher covers more of the plain, and less than 0 leaves most of it level.
    internal double PlainCover { get; init; } = 0.05;
    // Small hills in groups on top of them. They come out a little lower, because the land between two points is evened out.
    public double SmallHeight { get; init; } = 28;
    // Higher makes each hill wider, and higher groups cover more of the plain.
    internal double SmallCover { get; init; } = 0.12;
    internal double SmallGroups { get; init; } = 0.05;

    public bool Ravines { get; init; } = true;
    // Distance between the largest ravines.
    public double RavineSize { get; init; } = 1250;
    // Of the largest ones, as a share of their distance.
    public double RavineDepth { get; init; } = 0.041;
    // Depth of each layer compared with the one before. Each is half as large.
    public double RavineDetail { get; init; } = 0.41;
    // 0 lets small ravines run beside large ones. Higher turns them to the side.
    public double RavineBranching { get; init; } = 3;

    public bool Volcanoes { get; init; } = true;
    // The chance that a square of 9.5 km has one.
    public double VolcanoShare { get; init; } = 0.22;
    // The share of volcanoes with a crater. One side of it is open.
    public double CraterShare { get; init; } = 0.4;

    // As in MassifRecipe.
    public double GrowthLine { get; init; } = 290;
    public double GrowthSlope { get; init; } = 200;

    // The sum of all layers when each is highest.
    private double Carved => Ravines ? RavineSize * RavineDepth / (1 - RavineDetail) : 0;
    internal override double Highest => (Raised ? 1.45 * Height + Carved + (Foothills ? FoothillHeight : 0) : 0) + (Foothills ? PlainHeight + SmallHeight : 0);
    internal override double Scale(LandShape shape) => Raised ? shape.Scale : Foothills && PlainHeight + SmallHeight > 0 ? 1 : 0;
    internal override double Ashen => 1.15 * Height;
    internal override ILandShapes Shapes(uint seed) => new RangeShapes(seed, this);
}

internal sealed class RangeShapes : ILandShapes
{
    private readonly RangeRecipe recipe;
    private readonly uint key;
    // Ranges of one world prefer one direction, as if its land had been pushed together.
    private readonly double alongX, alongY;

    public RangeShapes(uint seed, RangeRecipe recipe)
    {
        (this.recipe, this.seed, key) = (recipe, seed, Noise.Mix(unchecked(seed + 0x51ed270bu)));
        (alongX, alongY) = Direction(Noise.Mix(key ^ 0x9e3779b9u));
        blocks = new(1 << 12, Lay);
    }

    // The part of the land that has no details, at one point.
    // Rise is the height of the mountain without any hills.
    private readonly record struct Base(double Height, double Mountain, double Calm, double Volcano, double Rise)
    {
        public static Base operator +(Base a, Base b) => new(a.Height + b.Height, a.Mountain + b.Mountain, a.Calm + b.Calm, a.Volcano + b.Volcano, a.Rise + b.Rise);
        public static Base operator *(Base a, double b) => new(a.Height * b, a.Mountain * b, a.Calm * b, a.Volcano * b, a.Rise * b);
    }
    // It changes so slowly that a point every so many metres is enough. The land in between is a smooth surface.
    private const int Pitch = 32, Side = 8;
    private readonly Memory<Base[]> blocks;
    private Base[] Lay(long a, long b)
    {
        var made = new Base[Side * Side];
        for (int k = 0; k < made.Length; k++) made[k] = Lie((a * Side + k % Side) * (double)Pitch, (b * Side + k / Side) * (double)Pitch);
        return made;
    }

    private Base Around(double x, double y)
    {
        double a = Math.Floor(x / Pitch), b = Math.Floor(y / Pitch);
        Span<double> u = stackalloc double[4], v = stackalloc double[4];
        Weights(x / Pitch - a, u);
        Weights(y / Pitch - b, v);
        long left = (long)a - 1, low = (long)b - 1;
        Base sum = default;
        for (int j = 0; j < 4; j++)
        for (int i = 0; i < 4; i++)
            sum += blocks.Get((left + i) >> 3, (low + j) >> 3)![((low + j) & 7) * Side + ((left + i) & 7)] * (u[i] * v[j]);
        return sum;

        // Of a cubic B-spline, which has no edges anywhere.
        static void Weights(double t, Span<double> w)
        {
            double s = 1 - t;
            (w[0], w[1], w[2], w[3]) = (s * s * s / 6, (3 * t * t * t - 6 * t * t + 4) / 6, (3 * s * s * s - 6 * s * s + 4) / 6, t * t * t / 6);
        }
    }

    private static double Share(double v) => Math.Min(1, Math.Max(0, v));
    private static double Step(double from, double to, double v)
    {
        double t = Share((v - from) / (to - from));
        return t * t * (3 - 2 * t);
    }
    private static double Ease(double t) => t >= 1 ? 1 : 1 - (1 - t) * (1 - t);

    // Mostly between -1 and 1. Every map starts at another place of its grid, because noise is zero at the corners.
    private double Wave(uint k, double x, double y, double size)
    {
        uint own = Noise.Mix(unchecked(key + k * 7919));
        // Noise likes the directions of its grid, so every map has its grid turned by another angle.
        var (c, s) = (own & 3) switch { 0 => (1.0, 0.0), 1 => (0.8, 0.6), 2 => (0.6, 0.8), _ => (12 / 13.0, 5 / 13.0) };
        return 1.5 * Noise.Smooth(own, (x * c - y * s) / size + (own & 0xffff) / 65536.0, (x * s + y * c) / size + (own >> 16) / 65536.0);
    }

    // A random direction without a sine.
    private static (double X, double Y) Direction(uint random)
    {
        double x = (random & 0xffff) / 32768.0 - 1, y = (random >> 16) / 32768.0 - 1, l = Math.Sqrt(x * x + y * y);
        return l < 0.01 ? (1, 0) : (x / l, y / l);
    }

    // How high the crest and the foot of a range are at a place and how close it is, each from 0 to about 1. U and v are the bent
    // place in the direction of the ranges.
    private (double Crest, double Foot, double Near) Range(uint k, double x, double y, double a, double b, double u, double v, double wide, double gaps)
    {
        double here = Step(gaps - 0.42, gaps + 0.42, Wave(k + 1, a, b, 5200) + 0.25 * Wave(k + 6, a, b, 1900));
        if (here <= 0) return default;
        double w = wide * (0.6 + 0.4 * here) * (1 + 0.3 * Wave(k + 2, x, y, 2600));
        // Smaller bends keep the crest from being one even line.
        double jagged = recipe.Jagged;
        u += jagged * (340 * Wave(k + 7, a, b, 1500) + 170 * Wave(k + 8, a, b, 620));
        v += jagged * (340 * Wave(k + 9, a, b, 1500) + 170 * Wave(k + 10, a, b, 620));
        // The range lies along the line where a large map passes zero. Its value and how fast it changes tell how far away that is.
        const double e = 40;
        double size = recipe.Distance, n = Wave(k, u, v, size), dx = (Wave(k, u + e, v, size) - n) / e, dy = (Wave(k, u, v + e, size) - n) / e;
        double far = Math.Sqrt(n * n + 0.0004) / Math.Sqrt(dx * dx + dy * dy + 0.5625 / (size * size));
        // The foot is ragged and the crest is not.
        far *= 1 + (0.5 * Wave(k + 4, a, b, 1500) + 0.3 * Wave(k + 5, a, b, 650)) * Step(0.15, 1, far / w);
        double q = Math.Max(0, 1 - far / (1.35 * w)), f = Math.Max(0, 1 - far / (4.2 * w));
        // The body of the range is round on top and carries ridges. One follows the range and the others lead away from it to both sides. The
        // highest one counts at every place, so where the first is low the crest passes over to another.
        double body = q * q * (3 - 2 * q), middle = Math.Max(0, 1 - far / (1.1 * w)) * (0.78 + 0.5 * Wave(k + 11, x, y, 1300));
        double along = (a * alongX + b * alongY) + 420 * Wave(k + 12, x, y, 1500), across = b * alongX - a * alongY;
        double side = 1 - 1.5 * Math.Sqrt(Square(1.5 * Noise.Smooth(Noise.Mix(unchecked(key + (k + 13) * 7919)), along / 1500 + 0.37, across / 5200 + 0.61)) + 0.0009);
        // Both near each other join without a step.
        double apart = middle - 0.85 * side, net = 0.5 * (middle + 0.85 * side + Math.Sqrt(apart * apart + 0.004));
        // Peaks and saddles.
        double rise = 0.86 + 0.36 * Wave(k + 3, x, y, 2000) + 0.3 * Wave(k + 16, x, y, 900);
        double crest = body * Math.Max(0.25, rise) * (0.36 + 0.64 * Math.Max(0, net));
        return (here * crest, here * f * f * Math.Sqrt(f), Step(0, 0.8, here) * Math.Max(0, 1 - far / (3.4 * w + Math.Max(1, recipe.FoothillReach))));
    }
    private static double Square(double v) => v * v;

    // The two sets of ranges at a place.
    private ((double Crest, double Foot, double Near) First, (double Crest, double Foot, double Near) Second) Both(double x, double y)
    {
        double a = x + 1100 * Wave(1, x, y, 5000) + 330 * Wave(3, x, y, 1700), b = y + 1100 * Wave(2, x, y, 5000) + 330 * Wave(4, x, y, 1700);
        double u = (a * alongX + b * alongY) * 0.55, v = b * alongX - a * alongY, gaps = recipe.Gaps * 1.6 - 0.8;
        return (Range(100, x, y, a, b, u, v, recipe.Width, gaps), recipe.Knots > 0 ? Range(200, x, y, a, b, u, v, recipe.Width * 0.65, gaps + 0.33) : default);
    }
    private double Closer(double first, double second) => 1 - (1 - first) * (1 - Math.Min(1, recipe.Knots * second));

    // How close the nearest range is, from 0 far away to 1 on its crest. Volcanoes do not count. The map of ranges in WorldMaps.cs is made from it.
    public double Near(double x, double y)
    {
        if (!recipe.Raised) return 0;
        var (first, second) = Both(x, y);
        return Closer(first.Near, second.Near);
    }
    private static readonly RangeShapes?[] games = new RangeShapes?[8];
    private readonly uint seed;
    // The same in the game with a seed. Ranges stand at the same places whatever the player chooses.
    public static double Near(uint seed, double x, double y) => Game(seed).Near(x, y);
    private static RangeShapes Game(uint seed)
    {
        ref var slot = ref games[seed % (uint)games.Length];
        var shapes = Volatile.Read(ref slot);
        if (shapes?.seed != seed) Volatile.Write(ref slot, shapes = new(seed, new()));
        return shapes!;
    }

    // The same lines without gaps, without small bends and without an end to their reach: 1 on a line and lower the farther away, down to
    // the middle between two lines. Lowland.cs makes basins from it.
    public static double Flow(uint seed, double x, double y) => Game(seed).Flow(x, y);
    private double Flow(double x, double y)
    {
        double a = x + 1100 * Wave(1, x, y, 5000) + 330 * Wave(3, x, y, 1700), b = y + 1100 * Wave(2, x, y, 5000) + 330 * Wave(4, x, y, 1700);
        double u = (a * alongX + b * alongY) * 0.55, v = b * alongX - a * alongY;
        return Closer(From(100), From(200));

        double From(uint k)
        {
            double n = Wave(k, u, v, recipe.Distance);
            return 1 / (1 + 3 * Math.Sqrt(n * n + 0.0025));
        }
    }

    // Height of the mountain at a place without hills and ravines, in metres for medium height. Lakes, craters and the ravines of the plain
    // end where it begins.
    public double Rise(double x, double y) => recipe.Raised ? Math.Max(0, Around(x, y).Rise) : 0;
    // How much a place belongs to the plain, from 0 on a mountain to 1.
    public double Plain(double x, double y) => Math.Max(0, 1 - Rise(x, y) / 3);

    private Base Lie(double x, double y)
    {
        double top = recipe.Height;
        var (first, second) = recipe.Raised ? Both(x, y) : default;
        double knots = recipe.Knots, old = Step(-0.12, 0.12, Wave(20, x, y, 7000) + recipe.Old * 1.6 - 0.8);
        double core = Math.Sqrt(first.Crest * first.Crest + knots * knots * second.Crest * second.Crest), foot = 1 - (1 - Math.Min(1, first.Foot)) * (1 - Math.Min(1, knots * second.Foot));
        double h = top * core * (1 - 0.62 * old) + foot * 0.17 * top * (0.75 + 0.6 * Wave(33, x, y, 2600));

        var (cone, cleared, pit) = recipe is { Raised: true, Volcanoes: true } ? Cone(x, y) : default;
        h = Math.Max(0, h) * (1 - 0.9 * cleared);
        double rise = Math.Sqrt(h * h + cone * cone), height = rise, fire = cone * cone / (height * height + 1), mountain = Share(height / (0.42 * top));
        if (recipe.Foothills)
        {
            double near = Math.Max(Closer(first.Near, second.Near), 0.8 * Step(0, 0.4, 3 * cone / top));
            double middle = Bent(65, x, y, 600), large = Bent(60, x, y, 1300);
            double hills = 1.5 * Swell(large + 0.35 * middle, 0.42 * near - 0.12) + 0.4 * Swell(middle, 0.35 * near - 0.1);
            // They end where the mountain itself is steeper.
            height += recipe.FoothillHeight * near * (0.22 + 0.78 * near) * hills * (1 - Step(0.25, 0.8, mountain));
            height += recipe.PlainHeight * Swell(Bent(70, x, y, 950) + 0.3 * middle, recipe.PlainCover) * (1 - near * near);
            if (recipe.SmallHeight > 0 && near < 1) height += recipe.SmallHeight * Small() * (1 - near * near);
        }
        return new(height, mountain, (1 - 0.55 * old * (1 - fire)) * (1 - pit), fire, rise);

        // Hills 150 to 400 m wide, alone or joined by saddles, from 0 to 1.
        double Small()
        {
            // Groups of hills with level land between them.
            double groups = recipe.SmallGroups, group = Step(-0.35 - groups, 0.1 - groups, Wave(80, x, y, 1300) + 0.25 * Wave(81, x, y, 500));
            if (group == 0) return 0;
            double r = Share((Bent(83, x, y, 330) + 0.35 * Wave(87, x, y, 170) + recipe.SmallCover) / (1 + recipe.SmallCover));
            if (r == 0) return 0;
            // Level at the foot and round on top.
            double body = Math.Min(1, r * (1.6 - 0.6 * r) * Step(0, 0.22, r)), tall = 0.5 + 0.5 * Step(-0.5, 0.6, Wave(91, x, y, 700));
            // Small valleys, deepest half way up the sides.
            double valley = Math.Max(0, 1 - 2 * Math.Abs(Bent(94, x, y, 150)));
            return group * tall * Math.Max(0, body - 0.26 * 4 * body * (1 - body) * valley);
        }
        double Bent(uint k, double x, double y, double size) => Wave(k, x + 0.4 * size * Wave(k + 1, x, y, 1.3 * size), y + 0.4 * size * Wave(k + 2, x, y, 1.3 * size), size);
        // Round hills with level land between them. Cover says how much of the land they take.
        static double Swell(double n, double cover)
        {
            double r = Share((n + cover) / (1 + cover));
            return r * r * (3 - 2 * r) * (0.5 + 0.5 * r);
        }
    }

    // The height of a volcano, how much other mountains make room for it, and whether this is its crater, where nothing is cut.
    private (double Height, double Cleared, double Pit) Cone(double x, double y)
    {
        const double square = 9500;
        double i = Math.Floor(x / square), j = Math.Floor(y / square), h = 0, cleared = 0, pit = 0;
        for (double q = j - 1; q <= j + 1; q++)
        for (double p = i - 1; p <= i + 1; p++)
        {
            uint own = Noise.Mix(unchecked(Noise.Mix(key ^ (uint)(int)p) + (uint)(int)q + 31));
            double Random(uint k) => Noise.Mix(unchecked(own + k)) / 4294967296.0;
            if (Random(1) >= recipe.VolcanoShare) continue;
            double dx = x - (p + 0.2 + 0.6 * Random(2)) * square, dy = y - (q + 0.2 + 0.6 * Random(3)) * square, size = Random(4), radius = 3100 + 900 * size;
            double far = Math.Sqrt(dx * dx + dy * dy);
            if (far > 1.35 * radius) continue;
            far *= 1 + 0.13 * Wave(40, x, y, 1500);
            double up = Share(1 - far / radius);
            // Steeper and steeper towards the summit.
            double at = up, share;
            if (Random(5) < recipe.CraterShare)
            {
                // The rim is uneven, and one side of it is broken down.
                const double rim = 0.91;
                double bowl = Step(rim - 0.012, rim + 0.055, up + 0.03 * Wave(43, x, y, 420) + 0.012 * Wave(44, x, y, 170));
                var (sx, sy) = Direction(Noise.Mix(unchecked(own + 6)));
                double open = Step(0.15, 1, (dx * sx + dy * sy) / ((1 - rim) * radius)) * Step(0.66, 0.9, up);
                at = Math.Min(up, rim);
                share = Rise(at) - 0.13 * bowl - 0.17 * open * (1 - 0.6 * bowl);
                pit = Math.Max(pit, 0.9 * Step(rim - 0.05, rim + 0.02, up));
            }
            else share = Rise(at);
            h = Math.Max(h, recipe.Height * (1.1 + 0.25 * size) * share);
            cleared = Math.Max(cleared, Step(0.1, 0.7, up));
        }
        return (h, cleared, pit);
        static double Rise(double t) => t * t * (0.3 + 0.18 * t + 0.52 * t * t);
    }

    public double Height(double x, double y)
    {
        var land = Around(x, y);
        if (!recipe.Ravines || land.Height <= 0) return Math.Max(0, land.Height);
        double top = recipe.Height, size = recipe.RavineSize, mountain = land.Mountain;
        // Ravines grow with the height, so they run out on the way to the plain and never begin at an edge.
        double k = Share(land.Height / (0.42 * top)), part = mountain * mountain * (2 - mountain) * 0.4 + mountain * (1.6 - 0.6 * mountain) * 0.6;
        double deep = (part + (1 - part) * (0.05 + 0.55 * k * (1 - mountain))) * Step(0, 60, land.Height) * land.Calm;
        if (deep <= 0) return land.Height;

        // Which way is down. Read from a wide area, or ravines would turn in circles around small hills.
        const double wide = 56;
        double west = Around(x - wide, y).Height, east = Around(x + wide, y).Height, south = Around(x, y - wide).Height, north = Around(x, y + wide).Height;
        double sx = (east - west) / (2 * wide), sy = (north - south) / (2 * wide), steep = Math.Sqrt(sx * sx + sy * sy);
        // There is 1 on a crest and -1 in a bed. Ravines end before both, because the way down turns so quickly there that they would
        // become a row of notches.
        double lift = 2 * (land.Height - (west + east + south + north) / 4) / wide, there = lift / (Math.Abs(lift) + steep + 0.03), much = Ease(3 * steep) * (1 - Step(0.3, 0.8, Math.Abs(there)));
        there *= 0.6 * Step(0.25, 0.6, mountain);
        (sx, sy) = steep > 1e-9 ? (sx / steep, sy / steep) : (1, 0);
        double h = land.Height, depth = recipe.RavineDepth * size * deep, lean = 2 * Math.PI * recipe.RavineDepth * recipe.RavineBranching;
        for (uint i = 0; i < 6; i++)
        {
            // Nobody sees layers that are only centimetres deep, and most of the land has no others.
            double seen = Step(0.1, 0.3, depth);
            if (seen == 0) break;
            double wx = x + 0.22 * size * Wave(300 + i, x, y, 1.5 * size), wy = y + 0.22 * size * Wave(320 + i, x, y, 1.5 * size), l = Math.Sqrt(sx * sx + sy * sy);
            var (side, crest) = MassifShapes.Stripes(wx / size, wy / size, -sy / l, sx / l, key + 340 + i);
            // Blended stripes are weak where they do not fit together. Most get their full strength back.
            double strength = Math.Sqrt(side * side + crest * crest), full = Math.Min(1, 2.5 * strength) / Math.Max(strength, 1e-9);
            (side, crest) = (side * full, crest * full);
            there += (crest - there) * much;
            h += depth * there * seen;
            // The sides of a ravine count as slopes for the next layer.
            double turn = side < 0 ? lean : -lean;
            (sx, sy) = (sx - sy / l * turn, sy + sx / l * turn);
            much = (1 - (1 - much) * Math.Sqrt(1 - much)) * Ease(1.3 * Math.Abs(side));
            size /= 2;
            depth *= recipe.RavineDetail;
        }
        return Math.Max(0, h);
    }

    public double TreeLine(LandShape shape, double x, double y) => recipe.GrowthLine * shape.Scale * shape.HeightShare;
    public double Bareness(LandShape shape, double x, double y, double height, double slope)
    {
        double share = Math.Max(0, height) / Math.Max(TreeLine(shape, x, y), 1);
        return slope / (recipe.GrowthSlope * shape.SlopeShare) + share * share;
    }

    public RockMix Rocks(double x, double y) => new(0, 0, Around(x, y).Volcano);

    // The highest summit within a few kilometres.
    public (double X, double Y)? Sight(double x, double y)
    {
        double best = 0;
        (double, double)? found = null;
        for (int j = -10; j <= 10; j++)
        for (int i = -10; i <= 10; i++)
            if (Lie(x + i * 400, y + j * 400).Height is var h && h > best) (best, found) = (h, (x + i * 400, y + j * 400));
        return found;
    }
}
