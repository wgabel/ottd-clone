namespace Transport.World;

// How low every place lies among all places of its world: 0 in the deepest basin and 1 on the highest land. The land falls from the lines
// of the ranges into basins between them, so mountains stand high and water gathers far away from them. Water.cs fills the lowest places.
//
// A world is only a few kilometres wide and basins are about as large, so the average of all worlds says little about one of them. The
// region of the places is measured once for each seed instead. It is still a formula of the seed, and nothing is saved.
public sealed class Lowland
{
    // The width of the measured square around the origin, and how far apart its points are, in metres.
    private const double Measured = 10000, Apart = 100;
    private const int Steps = 256;
    // Sizes of the small basins and of the bays along shores, in metres.
    private const double Basins = 3000, Bays = 520;
    private readonly uint seed, key;
    private readonly double[] shares;

    private Lowland(uint seed)
    {
        (this.seed, key) = (seed, Noise.Mix(seed ^ 0x3AD8025Fu));
        const int side = (int)(Measured / Apart);
        var all = new double[side * side];
        for (int i = 0; i < all.Length; i++) all[i] = Raw((i % side + 0.5) * Apart - Measured / 2, (i / side + 0.5) * Apart - Measured / 2);
        Array.Sort(all);
        shares = [.. Enumerable.Range(0, Steps + 1).Select(i => all[(int)((long)i * (all.Length - 1) / Steps)])];
    }

    private static readonly Lowland?[] games = new Lowland?[8];
    public static Lowland Of(uint seed)
    {
        ref var slot = ref games[seed % (uint)games.Length];
        var known = Volatile.Read(ref slot);
        if (known?.seed != seed) Volatile.Write(ref slot, known = new(seed));
        return known!;
    }

    // The share of the world that lies lower.
    public double Share(double x, double y) => Noise.Share(shares, Raw(x, y));

    // How high the land lies, from 0 at a shore to 1 on the highest land. Its slopes are gentler than those of Share, which spreads all land
    // evenly. From is the share of the land that lies below.
    public double Height(double x, double y, double from)
    {
        double at = from * Steps, low = shares[(int)at] + (shares[(int)at + 1] - shares[(int)at]) * (at - (int)at);
        return Math.Min(1, Math.Max(0, (Raw(x, y) - low) / (shares[Steps] - low)));
    }

    // Small basins and bays run out towards the lines of the ranges, or water would stand at mountains.
    private double Raw(double x, double y)
    {
        double flow = RangeShapes.Flow(seed, x, y), low = Math.Min(1, Math.Max(0, (0.85 - flow) / 0.35));
        // Every noise has its grid turned by another angle.
        double u = x + (key & 0xffff), v = y + (key >> 16);
        return flow + low * (0.25 * Noise.Smooth(key ^ 1, (0.8 * u - 0.6 * v) / Basins, (0.6 * u + 0.8 * v) / Basins) +
            0.045 * Noise.Smooth(key ^ 2, (0.6 * u - 0.8 * v) / Bays, (0.8 * u + 0.6 * v) / Bays) + 0.005 * Noise.Smooth(key ^ 3, u / 190, v / 190));
    }
}
