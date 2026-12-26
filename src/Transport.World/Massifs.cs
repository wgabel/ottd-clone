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

    // From the main shape to height. A higher steepness keeps more of the land low and makes summits more pointed. Without
    // this step height grows evenly.
    public bool Profile { get; init; } = true;
    public double Height { get; init; } = 380;
    public double Steepness { get; init; } = 2;

    // Crests that run down from the summits. Depth is the share of the height that is missing between them.
    public bool Ridges { get; init; } = true;
    public double RidgeDepth { get; init; } = 0.6;
    public double RidgeSize { get; init; } = 300;
    public double RidgeSharpness { get; init; } = 2;

    public bool Bumps { get; init; } = true;
    public double BumpHeight { get; init; } = 80;
    public double BumpSize { get; init; } = 165;

    // Small sharp crests on the upper parts.
    public bool Crags { get; init; } = true;
    public double CragHeight { get; init; } = 45;
    public double CragSize { get; init; } = 100;

    public bool Grooves { get; init; } = true;
    public double GrooveDepth { get; init; } = 14;
    public double GrooveSize { get; init; } = 46;
    public bool Ledges { get; init; } = true;
    public double LedgeHeight { get; init; } = 21;
    // Usual width of their shapes along the slope.
    public double LedgeSize { get; init; } = 80;
    public double LedgeStrength { get; init; } = 0.5;

    // In some areas the way up has a wide flat step at one height, so low mountains have a flat top. Share is that of the land with mountains.
    public bool Tables { get; init; } = true;
    public double TableShare { get; init; } = 0.15;
    public double TableHeight { get; init; } = 62;
    // Usual size of an area with flat tops. Smaller ones would cut through single mountains.
    public double TableSize { get; init; } = 2000;

    internal override double Highest
    {
        get
        {
            double all = Height + 1.2 * BumpHeight + CragHeight + LedgeHeight * 0.5;
            // The sides of table land are twice as steep, so they can rise above everything else.
            return Math.Max(all, Tables ? Math.Min(2 * all, 1.1 * TableHeight + 0.06 * all) : 0);
        }
    }
    internal override ILandShapes Shapes(uint seed) => new MassifShapes(seed, this);
}

internal sealed class MassifShapes(uint seed, MassifRecipe recipe) : ILandShapes
{
    private readonly uint key = Noise.Mix(unchecked(seed + 0x2545f491u));

    private static double Step(double from, double to, double v)
    {
        double t = Math.Min(1, Math.Max(0, (v - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }
    private double Wave(double x, double y, double size, uint k) => Noise.Smooth(unchecked(key + k), x / size, y / size);
    // 1 on lines and 0 between them.
    private double Fold(double x, double y, double size, double sharp, uint k) => 1 - Math.Min(1, Math.Abs(Wave(x, y, size, k)) * sharp);

    // The main shape, from 0 on the plain to 1 on the highest summit.
    private double Mass(double x, double y)
    {
        double mass = 1;
        if (recipe.Regions)
        {
            double t = (WorldMaps.Mountains.At(seed, x, y, recipe.RegionSize) - recipe.Plain) / (1 - recipe.Plain);
            if (t <= 0) return 0;
            mass = Step(0, 0.7, t);
        }
        return recipe.Shape ? mass * WorldMaps.MountainMass.At(seed, x, y, recipe.ShapeSize) : mass;
    }

    public double Height(double x, double y)
    {
        double mass = Mass(x, y);
        if (mass <= 0) return 0;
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
        double h = recipe.Height * part;
        double a = x + Wave(x, y, 170, 1) * 60, b = y + Wave(x, y, 170, 2) * 60;
        if (recipe.Ridges)
        {
            // Summits keep their height, so crests meet there.
            double near = mass * mass * mass;
            near *= near;
            double crest = 0.75 * Fold(a, b, recipe.RidgeSize, recipe.RidgeSharpness, 3) + 0.25 * Fold(a, b, recipe.RidgeSize * 0.4, recipe.RidgeSharpness, 4);
            h *= 1 - recipe.RidgeDepth * (1 - crest) * (1 - near * near);
        }
        if (recipe.Bumps) h += recipe.BumpHeight * mass * (Math.Max(0, Wave(a, b, recipe.BumpSize, 5) + 0.2) + 0.35 * Math.Max(0, Wave(a, b, recipe.BumpSize * 0.42, 6)));
        if (recipe.Crags)
        {
            double fold = Fold(a, b, recipe.CragSize, 2.2, 7);
            h += recipe.CragHeight * mass * mass * fold * fold;
        }
        double much = Step(20, 80, h);
        a = x + Wave(x, y, 60, 8) * 30;
        b = y + Wave(x, y, 60, 9) * 30;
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
