namespace Transport.World;

// Which of the three rules below the land of the detail lab follows.
public sealed record DetailShape(bool Bent = true, bool Ridged = true, bool Worn = true);

// Simple land for the detail lab. No game has it. It consists of layers of noise, and each level of detail adds one that is half as
// wide as the last. A level is only asked for heights that stand far enough apart to show its layers.
//
// Three rules make it look like worn mountains. All layers are read at a bent place, so that ridges wind. Wide layers have sharp crests. And
// a layer is weaker where the wider ones are already steep, which leaves smooth flanks and rough tops, much like erosion does.
//
// Strength changes the layers that are finer than the 8 m between corners of the land in games, and Last is the finest one that there is.
public sealed class DetailLand(uint seed, double strength = 1, DetailShape? shape = null, int last = DetailLand.Levels - 1)
{
    private readonly DetailShape shape = shape ?? new();

    // Metres between corners at level 0. Every further level has half as many.
    public const double Widest = 512;
    public const int Levels = 15;
    // The level with a corner every 8 m, as in the land of games.
    public const int Rules = 6;
    // A layer is this many times as wide as the distance between corners, so that they can show it.
    private const double Wave = 4;
    // How far level 0 rises in metres, and the share of it that each further layer has.
    private const double First = 520, Share = 0.47, FineShare = 0.42;
    // Layers up to here have sharp crests all over. Later ones take turns between crests and round bumps.
    private const int Crests = 4;
    // How much steep land weakens the layers on it.
    private const double Worn = 1.1;
    // Mountains stand in some regions, and the plains between them keep this share of all layers.
    private const double Regions = 9000, Calm = 0.12, Swell = 260;
    // How wide the bends are, and how far they move a place, in metres.
    private static readonly (double Width, double Far)[] bends = [(3400, 620), (1100, 170), (340, 38)];

    public static double Spacing(int level) => Widest / (1 << level);

    // The height in metres with all layers up to a level.
    public double Height(double x, double y, int level)
    {
        double region = Read(40, x, y, Regions).Value, mountains = Step((region + 0.22) / 0.5), much = Calm + (1 - Calm) * mountains;
        double u = x, v = y;
        for (int i = 0; shape.Bent && i < bends.Length; i++)
        {
            var (width, far) = bends[i];
            (u, v) = (u + Read(41 + 2 * i, x, y, width).Value * far, v + Read(42 + 2 * i, x, y, width).Value * far);
        }
        double all = region * Swell, slopeX = 0, slopeY = 0;
        for (int i = 0; i <= Math.Min(level, last); i++)
        {
            double width = Wave * Spacing(i), high = Reach(i) * much;
            var (value, dx, dy) = Read(i, u, v, width);
            // The fold of a crest is a little round, or it would be a jagged line of triangles.
            if (shape.Ridged && (i <= Crests || i % 2 == 1))
            {
                double fold = Math.Sqrt(value * value + 0.0025), turn = -1.7 * value / fold;
                (value, dx, dy) = (0.45 - 1.7 * fold, dx * turn, dy * turn);
            }
            (slopeX, slopeY) = (slopeX + dx * high / width, slopeY + dy * high / width);
            all += value * high / (1 + (shape.Worn ? Worn : 0) * (slopeX * slopeX + slopeY * slopeY));
        }
        return all;
    }

    // The most that a level can add to the height of the one before it, in metres.
    public double Most(int level) => Reach(level) * 1.3;

    private double Reach(int level) =>
        First * Math.Pow(Share, Math.Min(level, Rules)) * Math.Pow(FineShare, Math.Max(0, level - Rules)) * (level > Rules ? strength : 1);

    private static double Step(double t) => (t = Math.Clamp(t, 0, 1)) * t * (3 - 2 * t);

    // Noise of a width, and how it changes along both axes over that width. Every kind has its grid turned and moved, or all would be zero at the
    // same places.
    private (double Value, double X, double Y) Read(int kind, double x, double y, double width)
    {
        uint key = Noise.Mix(seed + (uint)kind * 0x9E3779B9);
        var (sin, cos) = Math.SinCos(kind * 0.7 + 0.3);
        double a = (x * cos - y * sin) / width + (key & 0xff) / 256.0, b = (x * sin + y * cos) / width + (key >> 8 & 0xff) / 256.0;
        var (value, da, db) = Sloped(key, a, b);
        return (value, da * cos + db * sin, db * cos - da * sin);
    }

    // The same noise as Noise.Smooth, with its slopes.
    private static (double Value, double X, double Y) Sloped(uint key, double x, double y)
    {
        double left = Math.Floor(x), low = Math.Floor(y), u = x - left, v = y - low;
        uint i = unchecked((uint)(long)left), j = unchecked((uint)(long)low);
        var (ax, ay) = Way(key, i, j);
        var (bx, by) = Way(key, i + 1, j);
        var (cx, cy) = Way(key, i, j + 1);
        var (dx, dy) = Way(key, i + 1, j + 1);
        double a = ax * u + ay * v, b = bx * (u - 1) + by * v, c = cx * u + cy * (v - 1), d = dx * (u - 1) + dy * (v - 1);
        double s = u * u * u * (u * (u * 6 - 15) + 10), t = v * v * v * (v * (v * 6 - 15) + 10);
        double ds = 30 * u * u * (u - 1) * (u - 1), dt = 30 * v * v * (v - 1) * (v - 1);
        double Mix(double p, double q, double r, double w) => (p * (1 - s) + q * s) * (1 - t) + (r * (1 - s) + w * s) * t;
        return (Mix(a, b, c, d), Mix(ax, bx, cx, dx) + ds * ((b - a) * (1 - t) + (d - c) * t), Mix(ay, by, cy, dy) + dt * ((c - a) * (1 - s) + (d - b) * s));
    }

    private static (double X, double Y) Way(uint key, uint i, uint j)
    {
        const double d = 0.7071067811865476;
        return (Noise.Mix(unchecked(Noise.Mix(key ^ i) + j)) & 7) switch
        {
            0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), 3 => (0, -1), 4 => (d, d), 5 => (d, -d), 6 => (-d, d), _ => (-d, -d)
        };
    }
}
