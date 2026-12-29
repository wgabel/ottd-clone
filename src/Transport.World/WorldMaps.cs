namespace Transport.World;

// A map answers one question about any place in the world, for example how wet it is. The answer is a share of the land
// from 0 to 1, so a value above 0.7 always marks the 30% of the land where the map is highest. It is a formula. Nothing is
// stored and every place can be asked in any order.
// Size is the usual size of its shapes in metres. A sublayer has smaller shapes and belongs to a main map. Rules read it
// only together with that map.
// Region is a much larger map that this one leans on. Pull says how strongly. Where the region is high, high values are common
// here, and rare elsewhere. A value above 0.7 still marks 30% of all land, but no longer 30% of every part of it.
// A broad map has plain round shapes, for regions. A map with a formula of its own is no noise. Even means that the formula already gives
// shares of the land.
public sealed class WorldMap(string name, double size, WorldMap? main = null, WorldMap? region = null, double pull = 0, bool broad = false, Func<uint, double, double, double>? formula = null, bool even = false)
{
    public string Name { get; } = name;
    public double Size { get; } = size;
    public WorldMap? Main { get; } = main;
    public WorldMap? Region { get; } = region;
    // Random numbers come from the name, so adding or reordering maps never changes the others.
    private readonly uint channel = name.Aggregate(2166136261u, (hash, letter) => unchecked((hash ^ letter) * 16777619));
    private readonly double[] shares = even ? [] : formula != null || region is { IsNoise: false } ? Noise.Shares((x, y) => (formula?.Invoke(77, x * size, y * size) ?? (broad ? Noise.Broad(77, x, y) : Noise.Bent(77, x, y))) + (region == null ? 0 : pull * region.Field(78, x * region.Size, y * region.Size, region.Size)))
        : Noise.Shares(broad, region == null ? 0 : pull);
    private bool IsNoise => formula == null;

    public double At(uint seed, double x, double y) => At(seed, x, y, Size);
    // With shapes of another size. The region keeps its own.
    public double At(uint seed, double x, double y, double size)
    {
        double value = Field(seed, x, y, size);
        if (even) return value;
        return Noise.Share(shares, Region == null ? value : value + pull * Region.Field(seed, x, y, Region.Size));
    }

    private double Field(uint seed, double x, double y, double size)
    {
        if (formula != null) return formula(seed, x, y);
        uint key = Noise.Mix(unchecked(Noise.Mix(seed) + channel));
        return broad ? Noise.Broad(key, x / size, y / size) : Noise.Bent(key, x / size, y / size);
    }
}

// All maps of the world. To extend it, add a map here and use it in a rule. Main maps and sublayers are enough for rules,
// because one rule can read several maps. Regions only make parts of the world differ from each other. No rule reads them.
// A map that needs others may only read those listed before it. Height comes first and water follows it.
public static class WorldMaps
{
    public static readonly WorldMap
        // How close the nearest range of mountains is, 1 on a crest. Ranges.cs makes the mountains and everything else asks it where they stand.
        Ranges = new("ranges", 12750, formula: RangeShapes.Near),
        // The next four are only for the older mountains in the mountain workshop, so they are not in the list below.
        HighLand = new("high land", 11000, broad: true),
        // MountainKinds.cs and Massifs.cs turn these three into height. Mountains tells where regions of mountains lie.
        Mountains = new("mountains", 3800, region: HighLand, pull: 0.7),
        MountainPeaks = new("mountain peaks", 330, Mountains),
        // The main shape of single mountains.
        MountainMass = new("mountain mass", 1400, Mountains),
        // Where the heavy fighting was. Only the crater workshop reads it so far.
        Impacts = new("impacts", 1900),
        // How low a place lies, 0 in the deepest basin. Water.cs fills the lowest places.
        Lowland = new("lowland", 3500, formula: (seed, x, y) => World.Lowland.Of(seed).Share(x, y), even: true),
        // What the ground holds, see Riches.cs. There is more iron near ranges.
        Coal = new("coal", 1300),
        Iron = new("iron", 1200, region: Ranges, pull: 0.4),
        Oil = new("oil", 1200),
        // Wet parts of the world have great forests with few clearings and dry ones are open plains.
        WetLand = new("wet land", 9000, broad: true),
        Moisture = new("moisture", 1500, region: WetLand, pull: 0.9),
        // Land that was farmed for a long time, more of it in wet parts of the world. Riches.cs keeps it to moist and low land.
        Fertile = new("fertile land", 1700, region: WetLand, pull: 0.5),
        Swamp = new("swamp", 420, Moisture),
        Sand = new("sand", 440, Moisture),
        // Stretches of shore where plants grow in the water.
        Reedbeds = new("reedbeds", 90, Moisture),
        TreeType = new("tree type", 600, Moisture),
        Clearings = new("clearings", 170, Moisture, WetLand, 0.5),
        // Old and young parts of forests.
        TreeAge = new("tree age", 110, Moisture),
        Meadow = new("meadow", 45, Moisture),
        Flowers = new("flowers", 70, Moisture),
        FlowerColor = new("flower color", 160, Moisture),
        Ruin = new("ruin", 2100),
        Concrete = new("concrete", 190, Ruin),
        Rubble = new("rubble", 60, Ruin),
        // Large parts of the world whose open land has textures of its own. Each stretches over several regions. Only the picture reads it.
        Country = new("country", 5200),
        // How hard the land is to cross on foot. PlaceGround.cs reads it, so it gives places their uneven shape.
        Footing = new("footing", 170);

    public static readonly IReadOnlyList<WorldMap> All =
        [Ranges, Impacts, Lowland, Coal, Iron, Oil, WetLand, Moisture, Fertile, Swamp, Sand, Reedbeds, TreeType, Clearings, TreeAge, Meadow, Flowers, FlowerColor, Ruin, Concrete, Rubble, Country, Footing];
}

// Smooth random fields. They use only basic arithmetic on doubles, which gives the same result on every machine.
internal static class Noise
{
    public static uint Mix(uint v)
    {
        unchecked
        {
            v = (v ^ v >> 16) * 0x7feb352d;
            v = (v ^ v >> 15) * 0x846ca68b;
            return v ^ v >> 16;
        }
    }

    // Gradient noise. Every corner of a unit grid has a slope in one of eight directions.
    public static double Smooth(uint key, double x, double y)
    {
        double left = Math.Floor(x), low = Math.Floor(y), u = x - left, v = y - low;
        uint i = unchecked((uint)(long)left), j = unchecked((uint)(long)low);
        double Slope(uint a, uint b)
        {
            const double d = 0.7071067811865476;
            double dx = u - a, dy = v - b;
            return (Mix(unchecked(Mix(key ^ (i + a)) + j + b)) & 7) switch
            {
                0 => dx, 1 => -dx, 2 => dy, 3 => -dy, 4 => (dx + dy) * d, 5 => (dx - dy) * d, 6 => (dy - dx) * d, _ => -(dx + dy) * d
            };
        }
        double s = u * u * u * (u * (u * 6 - 15) + 10), t = v * v * v * (v * (v * 6 - 15) + 10);
        double bottom = Slope(0, 0) * (1 - s) + Slope(1, 0) * s, top = Slope(0, 1) * (1 - s) + Slope(1, 1) * s;
        return bottom * (1 - t) + top * t;
    }

    // Large shapes with smaller ones on top, read at a shifted place so that they do not come out round.
    public static double Bent(uint key, double x, double y)
    {
        double a = x + Smooth(key ^ 1, x, y) * 0.7, b = y + Smooth(key ^ 2, x, y) * 0.7;
        return Smooth(key ^ 3, a, b) + Smooth(key ^ 4, a * 2.1, b * 2.1) * 0.45 + Smooth(key ^ 5, a * 4.3, b * 4.3) * 0.2;
    }

    // Two sizes of plain shapes, which is enough for regions and quick. Noise is always zero at the corners of its grid, so
    // every world starts at another place in it. Otherwise the middle of no world could lie deep in a region.
    public static double Broad(uint key, double x, double y)
    {
        double a = x + Mix(key ^ 6) / 4294967296.0, b = y + Mix(key ^ 7) / 4294967296.0;
        return Smooth(key ^ 3, a, b) + Smooth(key ^ 4, a * 2.1, b * 2.1) * 0.45;
    }

    // The share of all land where the field is lower than the given value.
    public static double Share(double[] shares, double value)
    {
        int last = shares.Length - 1, low = 0, high = last;
        if (value <= shares[0]) return 0;
        if (value >= shares[last]) return 1;
        while (high - low > 1)
        {
            int middle = (low + high) / 2;
            if (shares[middle] <= value) low = middle; else high = middle;
        }
        return (low + (value - shares[low]) / (shares[high] - shares[low])) / last;
    }

    // The spread of values does not depend on the seed, so one fixed sample serves every world.
    public static double[] Shares(bool broad, double pull) => Shares((x, y) => (broad ? Broad(77, x, y) : Bent(77, x, y)) + (pull == 0 ? 0 : pull * Broad(78, x, y)));
    public static double[] Shares(Func<double, double, double> field)
    {
        const int side = 128, steps = 256;
        var values = new double[side * side];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = field(i % side * 0.73, i / side * 0.73);
        }
        Array.Sort(values);
        return [.. Enumerable.Range(0, steps + 1).Select(i => values[(int)((long)i * (values.Length - 1) / steps)])];
    }
}
