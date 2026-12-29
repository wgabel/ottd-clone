namespace Transport.World;

// How much of the plain is covered by lakes. Chosen once for the whole world.
public enum Lakes { None, Few, Medium, Many }

// Lakes of a world. They fill the lowest places of Lowland.cs, and all of them reach up to the plain. It is a formula of the seed and the
// place. Nothing is saved.
//
// Every 8 m has a sample that tells how far a place lies above or below the shore, from Dry on dry land to above 0 in a lake. Between them it is
// blended from the four nearest ones, as a graphics card does. The rules and every picture read the same samples, so a lake is
// exactly where it is drawn. Any thread may ask.
public sealed class Water
{
    public const int Cell = 8;
    // How far below the shore dry land is told apart.
    public const double Dry = -0.25;
    private const int Side = 8;
    private readonly uint seed;
    private readonly double cover;
    private readonly Func<double, double, double>? rise;
    private readonly Memory<double[]> pieces;

    // Rise is the height of the mountains at a place, if there are any.
    internal Water(uint seed, LandShape shape, Func<double, double, double>? rise)
    {
        (this.seed, this.rise) = (seed, rise);
        cover = shape.Lakes switch { Lakes.Few => 0.02, Lakes.Medium => 0.05, Lakes.Many => 0.1, _ => 0 };
        pieces = new(cover == 0 ? 1 : 1 << 12, Make);
    }

    public bool IsDry => cover == 0;
    // The share of the land that lies in lakes.
    internal double Cover => cover;

    // Above 0 is water.
    public double At(double x, double y)
    {
        if (IsDry) return Dry;
        double u = x / Cell - 0.5, v = y / Cell - 0.5, west = Math.Floor(u), south = Math.Floor(v);
        (u, v) = (u - west, v - south);
        long i = (long)west, j = (long)south;
        return (Sample(i, j) * (1 - u) + Sample(i + 1, j) * u) * (1 - v) + (Sample(i, j + 1) * (1 - u) + Sample(i + 1, j + 1) * u) * v;
    }

    // How many metres away the shore is, negative on land. It follows the slope of the level, so it is good near a shore only.
    // Places far from any lake are at -1000.
    public double Inside(double x, double y)
    {
        double level = At(x, y);
        if (level <= Dry + 0.01) return -1000;
        double a = At(x + Cell, y) - At(x - Cell, y), b = At(x, y + Cell) - At(x, y - Cell);
        return level / Math.Max(Math.Sqrt(a * a + b * b) / (2 * Cell), 0.0002);
    }

    // One sample, at ((i + 0.5) * Cell, (j + 0.5) * Cell).
    public double Sample(long i, long j) => IsDry ? Dry : pieces.Get(i >> 3, j >> 3)![(int)(j & 7) * Side + (int)(i & 7)];

    private double[] Make(long a, long b)
    {
        var all = new double[Side * Side];
        for (int k = 0; k < all.Length; k++) all[k] = Alone((a * Side + k % Side + 0.5) * Cell, (b * Side + k / Side + 0.5) * Cell);
        return all;
    }

    // How far below the shore a place lies, so above 0 is a lake. Mountains and the limit Dry are left out. Basins are wide and their sides
    // gentle, so a small share of the land lies between the shore and dry land.
    private const double Steep = 14;
    internal double Level(double x, double y) => Steep * (cover - WorldMaps.Lowland.At(seed, x, y));

    // The formula itself, for clients that show few places.
    public double Alone(double x, double y)
    {
        if (IsDry) return Dry;
        double level = Level(x, y);
        if (level <= Dry) return Dry;
        // Lakes end where a mountain begins, before it is 2 m high. See Relief.Keep.
        if (rise != null && level > Dry) level += Math.Clamp((rise(x, y) - 0.5) / 1.5, 0, 1) * Dry;
        return Math.Max(Dry, level);
    }
}
