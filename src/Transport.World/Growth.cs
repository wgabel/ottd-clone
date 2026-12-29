namespace Transport.World;

// How wet the land is and how much grows on it, both from 0 to 1. Everything has a cause in the land, and noise has no part in it:
//
//   Low land is wetter, because water gathers there.
//   Hollows are wetter than tops, because water runs from one to the other.
//   Less grows on slopes that face the sun and on steep ones.
//
// It reads the natural land without craters, which are too small and too many. It is a formula and nothing is saved. Any thread may ask.
public sealed class Growth
{
    // Metres between the points of the grid. The land in between is blended. Heights that a place is compared with lie farther apart.
    private const int Pitch = 32, Side = 8, Coarse = 64, Around = 5;
    // How many metres below its surroundings a place counts as a hollow, and the slope at which the sun makes all the difference.
    private const double Deep = 8, Lean = 0.12;
    // Towards the sun, as in Ink.cs of the client: it stands in the west and a little to the south of it.
    private const double SunX = -0.986, SunY = 0.164;
    private readonly record struct Spot(float Wet, float Much, float Shelter);
    private readonly Func<double, double, double> height;
    private readonly Lowland lowland;
    private readonly Memory<Spot[]> pieces;
    private readonly Memory<double[]> heights, means;

    internal Growth(uint seed, Func<double, double, double> height)
    {
        (this.height, lowland) = (height, Lowland.Of(seed));
        heights = new(1 << 10, (a, b) => Piece(a, b, (i, j) => height(i * (double)Coarse, j * (double)Coarse)));
        means = new(1 << 10, (a, b) => Piece(a, b, Mean));
        pieces = new(1 << 13, Make);
    }

    private static T[] Piece<T>(long a, long b, Func<long, long, T> at)
    {
        var all = new T[Side * Side];
        for (int k = 0; k < all.Length; k++) all[k] = at(a * Side + k % Side, b * Side + k / Side);
        return all;
    }
    private static T Point<T>(Memory<T[]> from, long i, long j) => from.Get(i >> 3, j >> 3)![(int)(j & 7) * Side + (int)(i & 7)];

    // The usual height within some 350 m. Close points count more.
    private double Mean(long i, long j)
    {
        double sum = 0, all = 0;
        for (int v = -Around; v <= Around; v++)
        for (int u = -Around; u <= Around; u++)
        {
            double w = 1 - (u * u + v * v) / (double)((Around + 1) * (Around + 1));
            if (w <= 0) continue;
            sum += w * Point(heights, i + u, j + v);
            all += w;
        }
        return sum / all;
    }

    private Spot[] Make(long a, long b)
    {
        const int row = Side + 2;
        var h = new double[row * row];
        for (int k = 0; k < h.Length; k++) h[k] = height((a * Side + k % row - 1) * (double)Pitch, (b * Side + k / row - 1) * (double)Pitch);
        return Piece(a, b, (i, j) =>
        {
            int k = (int)((j & 7) + 1) * row + (int)(i & 7) + 1;
            double x = i * (double)Pitch, y = j * (double)Pitch, dx = (h[k + 1] - h[k - 1]) / (2 * Pitch), dy = (h[k + row] - h[k - row]) / (2 * Pitch);
            double low = 1 - lowland.Share(x, y), hollow = Math.Clamp((Blend(x / Coarse, y / Coarse, (u, v) => Point(means, u, v)) - h[k]) / Deep, -1, 1);
            double shade = Math.Clamp((dx * SunX + dy * SunY) / Lean, -1, 1), steep = Math.Clamp((Math.Sqrt(dx * dx + dy * dy) - 0.12) / 0.25, 0, 1);
            return new Spot((float)Math.Clamp(low + 0.3 * hollow, 0, 1), (float)Share(0.55 * low + 0.22 * hollow + 0.13 * shade - 0.35 * steep), (float)(0.6 * hollow + 0.4 * shade));
        });
    }

    // How sheltered a place is, from -1 on a sunny top to 1 in a shaded hollow. Forests on mountains follow it, because all of a mountain is
    // high and steep.
    public double Shelter(double x, double y) => Blend(x / Pitch, y / Pitch, (i, j) => Point(pieces, i, j).Shelter);

    private static double Blend(double u, double v, Func<long, long, double> at)
    {
        double west = Math.Floor(u), south = Math.Floor(v);
        (u, v) = (u - west, v - south);
        long i = (long)west, j = (long)south;
        return (at(i, j) * (1 - u) + at(i + 1, j) * u) * (1 - v) + (at(i, j + 1) * (1 - u) + at(i + 1, j + 1) * u) * v;
    }

    // The sum of all causes as a share of the land, measured in many worlds. So 0.9 always marks the tenth where most grows.
    private static readonly double[] shares = [-0.698, -0.203, -0.070, 0.022, 0.084, 0.129, 0.165, 0.196, 0.225, 0.252, 0.277, 0.302, 0.327, 0.353, 0.379, 0.406, 0.433, 0.463, 0.492, 0.524, 0.7];
    private static double Share(double sum) => Noise.Share(shares, sum);

    // How much water the ground holds.
    public double Wet(double x, double y) => Blend(x / Pitch, y / Pitch, (i, j) => Point(pieces, i, j).Wet);
    // How much grows: bare soil up to 0.4, then dry grass up to 0.75, meadow up to 0.9 and forest above.
    public double At(double x, double y) => Blend(x / Pitch, y / Pitch, (i, j) => Point(pieces, i, j).Much);
}
