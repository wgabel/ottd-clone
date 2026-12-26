namespace Transport.World;

// All numbers that shape mountains, in metres unless they say otherwise, for medium height. The values here are those of the
// game. Every world uses them, and changing one moves the land of every world. Massifs.cs may replace them. The steps are in the order in which MountainShapes takes them, and each can be left out to see what it does.
public sealed record MountainRecipe : LandRecipe
{
    public static readonly MountainRecipe Game = new();

    // Where mountains are. Plain is the share of the world without any. Swell is how far the land rises in the middle of a
    // region before anything stands on it. Without this step there are mountains everywhere.
    public bool Regions { get; init; } = true;
    public double Plain { get; init; } = 0.6;
    public double RegionSize { get; init; } = WorldMaps.Mountains.Size;
    public double Swell { get; init; } = 26;

    // Which kind of mountain stands where. Without this step all kinds are mixed evenly.
    public bool Kinds { get; init; } = true;
    public double KindSize { get; init; } = WorldMaps.MountainKind.Size;

    // Valleys and passes. Floor is the share of the height that is left in the deepest ones.
    public bool Valleys { get; init; } = true;
    public double ValleySize { get; init; } = WorldMaps.MountainGaps.Size;
    public double ValleyFloor { get; init; } = 0.22;

    public bool Hills { get; init; } = true;
    public double HillHeight { get; init; } = 78;
    public double HillSize { get; init; } = 165;

    // Long connected ridges. A higher sharpness makes them narrower.
    public bool Ranges { get; init; } = true;
    public double RangeHeight { get; init; } = 140;
    public double RangeSize { get; init; } = 330;
    public double RangeSides { get; init; } = 58;
    public double RangeSharpness { get; init; } = 2.3;

    // Small summits that stand close together. Steepness is 1 for the usual slopes.
    public bool Crags { get; init; } = true;
    public double CragHeight { get; init; } = 150;
    public double CragSteepness { get; init; } = 1;
    public double CragSpacing { get; init; } = 105;

    // Single large summits. They stand where their own map is above Rarity. Ridged is the share of them that are long ridges
    // and the others have at least so many sides. With fewer than five a summit can be open on one side.
    public bool Peaks { get; init; } = true;
    public double PeakHeight { get; init; } = 250;
    public double PeakSteepness { get; init; } = 1;
    public double PeakSpacing { get; init; } = 250;
    public double PeakRarity { get; init; } = 0.64;
    public double PeakRidged { get; init; } = 0.5;
    public int PeakSides { get; init; } = 5;

    // How softly shapes run into each other, 1 for the usual amount. Without this step the higher one cuts the other off.
    public bool Blending { get; init; } = true;
    public double Blend { get; init; } = 1;

    // Wear. Grooves are cut by noise and do not follow the slope.
    public bool Grooves { get; init; } = true;
    public double GrooveDepth { get; init; } = 24;
    public double GrooveSize { get; init; } = 46;
    public bool Ledges { get; init; } = true;
    public double LedgeHeight { get; init; } = 21;
    public double LedgeStrength { get; init; } = 0.62;

    // Steps of table land.
    public bool Terraces { get; init; } = true;
    public double TerraceHeight { get; init; } = 26;

    internal override ILandShapes Shapes(uint seed) => new MountainShapes(seed, this);

    // It is the highest single shape and all that blending and steps can add to it.
    internal override double Highest
    {
        get
        {
            double shape = Math.Max(1.2 * (Swell + HillHeight) + 20, 1.17 * (26 + RangeHeight + 1.3 * RangeSides));
            shape = Math.Max(shape, Math.Max(Crags ? 1.3 * 1.17 * CragHeight : 0, Peaks ? 1.3 * PeakHeight : 0));
            double more = Math.Max(Math.Max(Blend, TerraceHeight / 26), LedgeHeight * LedgeStrength / (21 * 0.62));
            return shape + 45 * Math.Max(1, more);
        }
    }
}
