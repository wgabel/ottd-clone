namespace Transport.World;

// Numbers of a new way to make mountains, in metres for medium height unless they say otherwise. One main shape decides where
// every mountain, its summit and the valleys around it are, and all other steps are details in proportion to it. Only the
// mountain workshop uses it so far. The steps are in the order in which MassifShapes takes them, and each can be left out.
public sealed record MassifRecipe : LandRecipe
{
    public static readonly MassifRecipe Usual = new();

    // Where the plain is. Plain is its share of the world. Without this step mountains stand everywhere.
    public bool Regions { get; init; } = true;
    public double Plain { get; init; } = 0.6;
    public double RegionSize { get; init; } = WorldMaps.Mountains.Size;

    // The main shape. Its high places are summits and its low places valleys. Without it a region is one single rise.
    public bool Shape { get; init; } = true;
    public double ShapeSize { get; init; } = WorldMaps.MountainMass.Size;

    // How the main shape becomes height, see MountainKinds.cs. Steepness belongs to peaks, pillar size to towers and cone slope
    // to volcanoes. The slope is the usual one in percent, less at the foot and more at the top.
    public MountainForm Form { get; init; }
    public double PillarSize { get; init; } = 260;
    public double ConeSlope { get; init; } = 50;

    // From the main shape to height. A higher steepness keeps more of the land low and makes summits more pointed. Without
    // this step height grows evenly.
    public bool Profile { get; init; } = true;
    public double Height { get; init; } = 380;
    public double Steepness { get; init; } = 2;

    // Spurs run down the slope of the main shape, and smaller ones branch off their sides. Depth is the share of the height
    // that is missing between them low on a mountain. It is less high up.
    public bool Spurs { get; init; } = true;
    public double SpurSize { get; init; } = 200;
    public double SpurDepth { get; init; } = 0.9;
    // Size of each level compared with the one before.
    public double SpurShrink { get; init; } = 0.5;
    // 0 lets smaller spurs run beside larger ones, 1 lets them leave at 45 degrees and more at right angles.
    public double SpurBranching { get; init; } = 1;
    public double SpurVariation { get; init; } = 0.5;

    // The next step, crags and grooves are lines of noise that do not follow the slope and often close into rings. Spurs replace
    // them. They are kept, switched off, until the owner has compared both.
    // Depth is the share of the height that is missing between them.
    public bool Ridges { get; init; }
    public double RidgeDepth { get; init; } = 0.6;
    public double RidgeSize { get; init; } = 300;
    public double RidgeSharpness { get; init; } = 2;

    // Round hills on low land. They reach up to this height above the plain, and higher land stays as it is.
    public bool Bumps { get; init; } = true;
    public double BumpHeight { get; init; } = 50;
    public double BumpSize { get; init; } = 165;

    // Small sharp crests on the upper parts.
    public bool Crags { get; init; }
    public double CragHeight { get; init; } = 45;
    public double CragSize { get; init; } = 100;

    // The highest parts of the same mountains rise much higher. They stand deep inside the regions of mountains, with their summits
    // and valleys where the main shape has them. Times is how many times as high the highest summit gets. Share is that of the
    // world where the land rises more, so mountains outside of it stay as they are. Body is the part of the additional height
    // that is one wide mountain as large as the region. The rest follows the main shape, which is narrower and so steeper.
    public bool Giants { get; init; }
    public double GiantTimes { get; init; } = 4;
    public double GiantShare { get; init; } = 0.3;
    public double GiantBody { get; init; } = 0.6;

    public bool Grooves { get; init; }
    public double GrooveDepth { get; init; } = 14;
    public double GrooveSize { get; init; } = 46;
    public bool Ledges { get; init; } = true;
    public double LedgeHeight { get; init; } = 21;
    // Usual width of their shapes along the slope.
    public double LedgeSize { get; init; } = 80;
    public double LedgeStrength { get; init; } = 0.3;

    // In some areas the way up has a wide flat step at one height, so low mountains have a flat top. Share is that of the land with mountains.
    public bool Tables { get; init; } = true;
    public double TableShare { get; init; } = 0.15;
    public double TableHeight { get; init; } = 62;
    // Usual size of an area with flat tops. Smaller ones would cut through single mountains.
    public double TableSize { get; init; } = 2000;

    // Grass and trees climb the mountains. Line is the height where the last ones end on level land. Steep land is bare, from
    // Slope percent on low land and from less higher up, so green runs out in tongues along the gentle parts. Only the workshop
    // has it, because the rules of the game forbid building on rock and tell it by height.
    public bool Growth { get; init; } = true;
    public double GrowthLine { get; init; } = 450;
    public double GrowthSlope { get; init; } = 110;
    public override bool Green => Growth;

    internal override double Highest
    {
        get
        {
            double times = Giants ? Math.Max(1, GiantTimes) : 1;
            double all = Math.Max(Height * times, BumpHeight) + CragHeight * times + LedgeHeight * 0.5;
            // The sides of table land are twice as steep, so they can rise above everything else.
            return Math.Max(all, Tables ? Math.Min(2 * all, 1.1 * TableHeight + 0.06 * all) : 0);
        }
    }
    internal override ILandShapes Shapes(uint seed) => new MassifShapes(seed, this);
}

internal sealed class MassifShapes(uint seed, MassifRecipe recipe) : ILandShapes
{
    public double TreeLine(LandShape shape, double x, double y) => recipe.Growth ? recipe.GrowthLine * shape.Scale : 0;
    public double Bareness(LandShape shape, double x, double y, double height, double slope)
    {
        double line = TreeLine(shape, x, y), share = Math.Max(0, height) / Math.Max(line, 1);
        return line > 0 ? slope / recipe.GrowthSlope + share * share : Math.Max(height / shape.RockHeight, slope / shape.RockSlope);
    }

    private readonly uint key = Noise.Mix(unchecked(seed + 0x2545f491u));

    // One part of the height. Giants add a second one to the usual height at the same places. Its spurs, ridges and crags are larger
    // by the same number, and it has more levels of spurs, so the smallest ones are about as small as elsewhere. Key keeps the
    // random numbers of its details apart.
    private sealed record Part(bool Giant, double Times, int Levels, uint Key);
    private readonly Part usual = new(false, 1, 3, 0), giant = new(true, recipe.GiantTimes, 5, 100);

    private static double Step(double from, double to, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }
    private double Wave(double x, double y, double size, uint k) => Noise.Smooth(unchecked(key + k), x / size, y / size);
    // 1 on lines and 0 between them.
    private double Fold(double x, double y, double size, double sharp, uint k) => 1 - Math.Min(1, Math.Abs(Wave(x, y, size, k)) * sharp);

    // The main shape, from 0 on the plain to 1 on the highest summit. Giants read the same maps.
    private double Mass(Part g, double x, double y)
    {
        double mass = 1;
        if (recipe.Regions)
        {
            double plain = g.Giant ? Math.Max(recipe.Plain, 1 - recipe.GiantShare) : recipe.Plain, t = (WorldMaps.Mountains.At(seed, x, y, recipe.RegionSize) - plain) / (1 - plain);
            if (t <= 0) return 0;
            // A giant keeps rising up to the middle of its region, or it would have a flat top.
            mass = Step(0, g.Giant ? 1 : 0.7, t);
        }
        double shape = recipe.Shape ? WorldMaps.MountainMass.At(seed, x, y, recipe.ShapeSize) : 1;
        return mass * (g.Giant ? recipe.GiantBody + (1 - recipe.GiantBody) * shape : shape);
    }

    // Height without any detail.
    private double Rise(Part g, double x, double y, out double mass)
    {
        // Volcanoes know themselves how large they are.
        if (recipe.Form == MountainForm.Cone) return g.Giant ? mass = 0 : Cone(x, y, out mass);
        mass = Mass(g, x, y);
        if (mass <= 0) return 0;
        double height = recipe.Height * (g.Giant ? g.Times - 1 : 1);
        if (recipe.Form != MountainForm.Peak) return height * (mass = recipe.Profile ? Curve(g, x, y, mass) : mass);
        if (g.Giant) return height * mass;
        // Powers without Math.Pow, which may differ between machines. The steepness lies between two whole ones.
        double part = mass;
        if (recipe.Profile)
        {
            double whole = Math.Floor(recipe.Steepness), rest = recipe.Steepness - whole;
            // The root brings summits to a point.
            part = 1 - Math.Sqrt(1 - Math.Min(1, mass));
            for (int i = 1; i < whole; i++) part *= mass;
            part *= 1 - rest + rest * mass;
        }
        return recipe.Height * part;
    }

    // From the main shape to a share of the height, for every form but peaks and cones.
    private double Curve(Part g, double x, double y, double mass)
    {
        switch (recipe.Form)
        {
            case MountainForm.Round: return Step(0, 1, mass);
            case MountainForm.Table:
                // A gentle foot, a cliff and a top that is nearly level.
                double foot = Math.Min(1, mass / 0.4);
                return 0.35 * foot * foot + 0.57 * Step(0.4, 0.47, mass) + 0.08 * Step(0.47, 1, mass);
            case MountainForm.Dome:
                // Steep at once and rounder and rounder higher up.
                double left = 1 - Math.Max(0, mass - 0.3) / 0.7;
                return 0.08 * Math.Min(1, mass / 0.3) + 0.92 * (1 - left * left);
            default:
                // Pillars stand in groups where other mountains would be. Each has its own height.
                double group = Step(0.2, 0.55, mass), pillar = WorldMaps.MountainPeaks.At(seed, x, y, recipe.PillarSize * g.Times);
                return group * (0.12 + 0.88 * Step(0.55, 0.72, pillar) * (0.55 + 0.45 * Step(0.72, 1, pillar)));
        }
    }

    // Volcanoes. One at most stands in every square, on the highest place of the main shape that a few tries find there.
    private sealed record Volcano(double X, double Y, double Height, double Radius);
    private readonly double square = 1.6 * recipe.ShapeSize;
    private Memory<Volcano>? volcanoes;
    private Memory<Volcano> Volcanoes => volcanoes ??= new(1 << 12, Erupt);

    private Volcano? Erupt(long i, long j)
    {
        const int tries = 5;
        double best = 0.4, x = 0, y = 0;
        for (int k = 0; k < tries * tries; k++)
        {
            double px = (i + (k % tries + 0.5) / tries) * square, py = (j + (k / tries + 0.5) / tries) * square, mass = Mass(usual, px, py);
            if (mass > best) (best, x, y) = (mass, px, py);
        }
        if (best <= 0.4) return null;
        double height = recipe.Height * (0.55 + 0.45 * best + (recipe.Giants ? (giant.Times - 1) * Mass(giant, x, y) : 0));
        // Only so wide that places never have to look far for them.
        return new(x, y, height, Math.Min(height * 100 / recipe.ConeSlope, 2.2 * square));
    }

    private double Cone(double x, double y, out double part)
    {
        const int reach = 3;
        const double rim = 0.88;
        double h = 0, bent = 1 + 0.16 * Wave(x, y, 500, 60) + 0.08 * Wave(x, y, 170, 61);
        part = 0;
        long i = (long)Math.Floor(x / square), j = (long)Math.Floor(y / square);
        for (long b = j - reach; b <= j + reach; b++)
        for (long a = i - reach; a <= i + reach; a++)
        {
            if (Volcanoes.Get(a, b) is not { } v) continue;
            double dx = x - v.X, dy = y - v.Y, up = 1 - Math.Sqrt(dx * dx + dy * dy) * bent / v.Radius;
            if (up <= 0) continue;
            // Steeper and steeper up to the rim, and then down into the crater.
            double at = Math.Min(up, rim), share = at * (0.4 + 0.6 * at) - 0.1 * Step(rim, 0.95, up);
            if (share * v.Height > h) (h, part) = (share * v.Height, share);
        }
        return h;
    }

    // The share of the height that stays at a place between spurs. The way to draw them is that of the gullies in Erosion.cs,
    // but these belong to the land. Every place is calculated alone.
    private double Spurs(Part g, double x, double y, double h)
    {
        const double smallest = 4 * Relief.Cell;
        double largest = recipe.SpurSize * g.Times, size = largest, wide = size / 4;
        double west = Rise(g, x - wide, y, out _), east = Rise(g, x + wide, y, out _), south = Rise(g, x, y - wide, out _), north = Rise(g, x, y + wide, out _);
        // Slopes count in proportion to the highest summits, so the height of mountains does not change the pattern.
        double scale = 380 / recipe.Height, sx = (east - west) * scale / (2 * wide), sy = (north - south) * scale / (2 * wide), steep = Math.Sqrt(sx * sx + sy * sy);
        // There is 1 on a crest and -1 in a bed. The large shape has its own crests and valleys, where no spur can be.
        // It is measured against the slope, and spurs begin gently below a crest, or it would stand above them like a wall.
        double lift = 2 * (h - (west + east + south + north) / 4) * scale / wide, there = lift / (Math.Abs(lift) + steep + 0.02), much = Step(0, 0.3, steep) * (1 - there * there);
        (sx, sy) = steep > 1e-9 ? (sx / steep, sy / steep) : (1, 0);
        double lost = 0, all = 0, weight = 1;
        for (uint i = 0; i < g.Levels && size >= smallest; i++)
        {
            double bend = recipe.SpurVariation * size * 0.5, wx = x + bend * Wave(x, y, size * 1.7, g.Key + 20 + 3 * i), wy = y + bend * Wave(x, y, size * 1.7, g.Key + 21 + 3 * i);
            var (across, down) = Stripes(wx / size, wy / size, -sy, sx, key + g.Key + 40 + i);
            // Blended stripes are weak where they do not fit together. Most get their full strength back.
            double strength = Math.Sqrt(across * across + down * down), full = Math.Min(1, strength * 2) / Math.Max(strength, 1e-6);
            double turn = Math.Min(1, Math.Max(-1, down / Math.Max(strength, 1e-6)));
            // Sharp on the crest and in the bed. The roots are the sine and cosine of half the turn.
            double rise = (Math.Sqrt((1 - turn) / 2) - Math.Sqrt((1 + turn) / 2)) * strength * full;
            // Some beds are less deep than others.
            rise += (1 - rise) * recipe.SpurVariation * 0.8 * Math.Max(0, Wave(x, y, size * 2.3, g.Key + 22 + 3 * i));
            there += (rise - there) * much;
            lost += weight * (1 - there) / 2;
            all += weight;
            across *= full;
            much = (1 - (1 - much) * Math.Sqrt(1 - much)) * Ease(Math.Abs(across) * 1.2);
            // The next level runs down the side of this one. The direction jumps on crests and in beds, where nothing smaller is.
            double lean = across < 0 ? -recipe.SpurBranching : recipe.SpurBranching, l = Math.Sqrt(1 + lean * lean);
            (sx, sy) = ((sx - sy * lean) / l, (sy + sx * lean) / l);
            size *= recipe.SpurShrink;
            weight *= (1 + recipe.SpurShrink) / 2;
        }
        // High up valleys are not much deeper than spurs are wide, or their sides would be walls.
        return all > 0 ? 1 - recipe.SpurDepth * lost / all * largest / (largest + h) : 1;
    }

    // Grows from 0 to 1, quickly at first.
    private static double Ease(double t) => t >= 1 ? 1 : 1 - (1 - t) * (1 - t);

    // Stripes in the direction (-ay, ax) around random points, blended. Where they do not fit together one ends or splits.
    private static (double Across, double Down) Stripes(double x, double y, double ax, double ay, uint key)
    {
        double i = Math.Floor(x), j = Math.Floor(y), a = 0, d = 0, all = 0;
        for (int v = -1; v <= 1; v++)
        for (int u = -1; u <= 1; u++)
        {
            uint own = Noise.Mix(unchecked(Noise.Mix(unchecked((uint)(int)(i + u) + key * 7919)) ^ (uint)(int)(j + v)));
            double px = x - i - u - 0.2 - 0.6 * (own & 0xffff) / 65536.0, py = y - j - v - 0.2 - 0.6 * (own >> 16) / 65536.0;
            double w = 1 - (px * px + py * py) / 1.44;
            if (w <= 0) continue;
            w *= w;
            double at = px * ax + py * ay;
            (a, d, all) = (a + Sine(at) * w, d + Sine(at + 0.25) * w, all + w);
        }
        return all > 0 ? (a / all, d / all) : (0, 0);
    }

    // Close to the sine of a number of turns. Math.Sin may differ between machines.
    private static double Sine(double turns)
    {
        double t = turns - Math.Floor(turns + 0.5), s = 8 * t - 16 * t * Math.Abs(t);
        return s + 0.225 * (s * Math.Abs(s) - s);
    }

    // One part of the height with everything that belongs to its shape.
    private double Raise(Part g, double x, double y)
    {
        double h = Rise(g, x, y, out double mass);
        if (mass <= 0) return 0;
        if (recipe.Spurs) h *= Spurs(g, x, y, h);
        double bend = 170 * g.Times, far = 60 * g.Times, a = x + Wave(x, y, bend, g.Key + 1) * far, b = y + Wave(x, y, bend, g.Key + 2) * far;
        if (recipe.Ridges)
        {
            // Summits keep their height, so crests meet there.
            double near = mass * mass * mass, size = recipe.RidgeSize * g.Times;
            near *= near;
            double crest = 0.75 * Fold(a, b, size, recipe.RidgeSharpness, g.Key + 3) + 0.25 * Fold(a, b, size * 0.4, recipe.RidgeSharpness, g.Key + 4);
            h *= 1 - recipe.RidgeDepth * (1 - crest) * (1 - near * near);
        }
        if (!g.Giant && recipe.Bumps && h < recipe.BumpHeight)
        {
            // What is missing up to the height of hills, less and less towards it, so they end without an edge on a slope.
            double room = 1 - h / recipe.BumpHeight, bump = Math.Max(0, Wave(a, b, recipe.BumpSize, 5) + 0.2) + 0.35 * Math.Max(0, Wave(a, b, recipe.BumpSize * 0.42, 6));
            h += recipe.BumpHeight * room * room * Math.Min(1, bump) * Step(0, 0.5, mass);
        }
        if (recipe.Crags)
        {
            double fold = Fold(a, b, recipe.CragSize * g.Times, 2.2, g.Key + 7);
            h += recipe.CragHeight * (g.Giant ? g.Times - 1 : 1) * mass * mass * fold * fold;
        }
        return h;
    }

    public double Height(double x, double y)
    {
        double h = Raise(usual, x, y);
        if (recipe.Giants) h += Raise(giant, x, y);
        if (h <= 0) return 0;
        double much = Step(20, 80, h), a = x + Wave(x, y, 60, 8) * 30, b = y + Wave(x, y, 60, 9) * 30;
        if (recipe.Grooves) h -= much * recipe.GrooveDepth * (Math.Abs(Wave(a, b, recipe.GrooveSize, 10)) + 0.4 * Math.Abs(Wave(a, b, recipe.GrooveSize * 0.4, 11)));
        if (recipe.Ledges)
        {
            double q = h / recipe.LedgeHeight + Wave(x, y, recipe.LedgeSize, 12) * 1.6, u = q - Math.Floor(q);
            h += recipe.LedgeHeight * (Step(0.12, 0.62, u) - u) * recipe.LedgeStrength * much;
        }
        if (recipe.Tables && recipe.TableShare > 0)
        {
            double table = 1 - Step(recipe.TableShare * 0.7, recipe.TableShare, WorldMaps.MountainKind.At(seed, x, y, recipe.TableSize));
            if (table > 0)
            {
                // Steeper sides up to the edge of a nearly flat top.
                double top = recipe.TableHeight * (1 + 0.08 * Wave(x, y, 120, 13)) + 0.06 * h, side = h * 2, soft = 10, k = Math.Max(0, soft - Math.Abs(top - side)) / soft;
                // Tall mountains rise out of it, so it never cuts a summit off.
                h += (Math.Min(top, side) - k * k * soft / 4 - h) * table * (1 - Step(1.5 * top, 3 * top, h));
            }
        }
        return Math.Max(0, h);
    }
}
