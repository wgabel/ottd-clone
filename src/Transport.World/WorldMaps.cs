namespace Transport.World;

// A map answers one question about any place in the world, for example how wet it is. The answer is a share of the land
// from 0 to 1, so a value above 0.7 always marks the 30% of the land where the map is highest. It is a formula. Nothing is
// stored and every place can be asked in any order.
// Size is the usual size of its shapes in metres. A sublayer has smaller shapes and belongs to a main map. Rules read it
// only together with that map.
public sealed class WorldMap(string name, double size, WorldMap? main = null)
{
    public string Name { get; } = name;
    public double Size { get; } = size;
    public WorldMap? Main { get; } = main;
    // Random numbers come from the name, so adding or reordering maps never changes the others.
    private readonly uint channel = name.Aggregate(2166136261u, (hash, letter) => unchecked((hash ^ letter) * 16777619));

    public double At(uint seed, double x, double y) => At(seed, x, y, Size);
    // With shapes of another size.
    public double At(uint seed, double x, double y, double size) =>
        Noise.Share(Noise.Bent(Noise.Mix(unchecked(Noise.Mix(seed) + channel)), x / size, y / size));
}

// All maps of the world. To extend it, add a map here and use it in a rule. Two levels are enough, because one rule can
// read several maps. A map that needs others may only read those listed before it. Height comes first and water follows it.
public static class WorldMaps
{
    public static readonly WorldMap
        // Relief.cs turns these four into height. Mountains tells where regions of mountains lie.
        Mountains = new("mountains", 3800),
        MountainKind = new("mountain kind", 620, Mountains),
        MountainGaps = new("mountain gaps", 480, Mountains),
        MountainPeaks = new("mountain peaks", 330, Mountains),
        // The main shape of single mountains. Only the mountain workshop reads it so far.
        MountainMass = new("mountain mass", 1400, Mountains),
        // Where the heavy fighting was. Only the crater workshop reads it so far.
        Impacts = new("impacts", 1900),
        // Water.cs turns this one into lakes.
        Water = new("water", 1100),
        Moisture = new("moisture", 1500),
        Swamp = new("swamp", 420, Moisture),
        Sand = new("sand", 440, Moisture),
        // Stretches of shore where plants grow in the water.
        Reedbeds = new("reedbeds", 90, Moisture),
        TreeType = new("tree type", 600, Moisture),
        Clearings = new("clearings", 170, Moisture),
        Meadow = new("meadow", 45, Moisture),
        Flowers = new("flowers", 70, Moisture),
        FlowerColor = new("flower color", 160, Moisture),
        Ruin = new("ruin", 2100),
        Concrete = new("concrete", 190, Ruin),
        Rubble = new("rubble", 60, Ruin);

    public static readonly IReadOnlyList<WorldMap> All =
        [Mountains, MountainKind, MountainGaps, MountainPeaks, MountainMass, Impacts, Water, Moisture, Swamp, Sand, Reedbeds, TreeType, Clearings, Meadow, Flowers, FlowerColor, Ruin, Concrete, Rubble];
}

// Smooth random fields. They use only basic arithmetic on doubles, which gives the same result on every machine.
internal static class Noise
{
    private static readonly double[] shares = Measure();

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

    // The share of all land where the field is lower than the given value.
    public static double Share(double value)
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

    // Every map has the same spread of values, so one fixed sample serves them all.
    private static double[] Measure()
    {
        const int side = 128, steps = 256;
        var values = new double[side * side];
        for (int i = 0; i < values.Length; i++) values[i] = Bent(77, i % side * 0.73, i / side * 0.73);
        Array.Sort(values);
        return [.. Enumerable.Range(0, steps + 1).Select(i => values[(int)((long)i * (values.Length - 1) / steps)])];
    }
}
