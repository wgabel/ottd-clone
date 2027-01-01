using Godot;
using System;
using Transport.Presentation;

// How far the textures lift the land of the detail lab. Workers ask it for every corner. It must choose the same textures at the same places as
// ground() in detail.gdshader, or stones would not stand where they are painted.
internal sealed class DetailLift(DetailTricks tricks)
{
    // How far a texture reaches from its lowest to its highest spot, as a share of its size on the land.
    private const double High = 0.014, FineHigh = 0.03;
    // Corners further apart than this many metres cannot show any of it.
    private const double Coarsest = 2;
    // Steppe, moor, scree and slate, and how strongly each lifts. Grass is flatter than stones.
    public static readonly int[] Kinds = [0, 4, 23, 24];
    // The size of every fine copy in metres.
    public const double FineSize = 3.5;
    private static readonly double[] strong = [0.45, 0.45, 1, 1.5];
    private static readonly Lazy<Heights[]> heights = new(() => Array.ConvertAll(Kinds, k => new Heights(Terrain.Painted(k))));

    // Reads the textures. Workers may ask afterwards.
    public static void Prepare() => _ = heights.Value;

    public double At(DetailSpot spot)
    {
        if (spot.Step > Coarsest) return 0;
        double slope = Math.Sqrt(1 + spot.SlopeX * spot.SlopeX + spot.SlopeY * spot.SlopeY);
        // Straight up, a surface that leans has to move further to move as far outwards.
        var (sideX, sideY, top) = Parts(spot.SlopeX / slope, spot.SlopeY / slope, 1 / slope);
        Span<double> shares = stackalloc double[4];
        Shares(spot, shares);
        double sum = 0, all = 0;
        for (int i = 0; i < 4; i++)
        {
            if (shares[i] < 0.02) continue;
            double stands = 0, rises = 0;
            Add(i, spot.Y, -spot.Height, sideX);
            Add(i, spot.X, spot.Y, top);
            Add(i, spot.X, -spot.Height, sideY);
            double much = tricks.Has(DetailTricks.Heights) ? shares[i] * shares[i] * Math.Pow(2, stands * 9) : shares[i];
            sum += rises * strong[i] * much;
            all += much;

            void Add(int kind, double u, double v, double part)
            {
                if (part <= 0) return;
                double size = Terrain.Metres[Kinds[kind]], wide = Copy(kind, u, v, size, spot.Step) - heights.Value[kind].Middle;
                stands += wide * part;
                rises += wide * High * size * part;
                if (!tricks.Has(DetailTricks.Fine)) return;
                double fine = Copy(kind, u, v, FineSize, spot.Step) - heights.Value[kind].Middle;
                stands += fine * part;
                rises += fine * FineHigh * FineSize * part;
            }
        }
        return sum / all * Math.Min(slope, 1.8);
    }

    private (double X, double Y, double Top) Parts(double x, double y, double top)
    {
        if (!tricks.Has(DetailTricks.Sides)) return (0, 0, 1);
        (x, y, top) = (Sharp(x), Sharp(y), Sharp(top));
        double all = x + y + top;
        (x, y, top) = (Math.Max(0, x / all - 0.04), Math.Max(0, y / all - 0.04), Math.Max(0, top / all - 0.04));
        all = x + y + top;
        return (x / all, y / all, top / all);
        static double Sharp(double v) => Math.Pow(Math.Abs(v) + 0.001, 6);
    }

    private static void Shares(DetailSpot spot, Span<double> shares)
    {
        double torn = (Noise(spot.X * 0.021, spot.Y * 0.021) - 0.5) * 0.30 + (Noise(spot.X * 0.13, spot.Y * 0.13) - 0.5) * 0.16, steep = spot.Steep + torn;
        double rock = Step(0.50, 0.78, steep), green = 1 - Step(0.30, 0.55, steep), moor = Step(0.35, 0.65, Noise(spot.X * 0.006 + 9, spot.Y * 0.006 + 9));
        (shares[0], shares[1], shares[2], shares[3]) = (green * (1 - moor), green * moor, Math.Max(1 - green - rock, 0), rock);
    }

    // The height at one place of a texture that covers so many metres, seen by corners that are a step apart.
    private double Copy(int kind, double u, double v, double size, double step)
    {
        (u, v) = (u / size, v / size);
        if (!tricks.Has(DetailTricks.Repeats)) return heights.Value[kind].Read(u, v, step / size);
        double pick = Noise(u * 0.7 + Kinds[kind], v * 0.7 + Kinds[kind]) * 8, first = Math.Floor(pick), next = Step(0.3, 0.7, pick - first);
        double all = 0;
        if (next < 1) all += (1 - next) * heights.Value[kind].Read(u + Math.Sin(3 * first), v + Math.Sin(7 * first), step / size);
        if (next > 0) all += next * heights.Value[kind].Read(u + Math.Sin(3 * (first + 1)), v + Math.Sin(7 * (first + 1)), step / size);
        return all;
    }

    private static double Step(double from, double to, double at) => (at = Math.Clamp((at - from) / (to - from), 0, 1)) * at * (3 - 2 * at);

    private static double Noise(double x, double y)
    {
        double i = Math.Floor(x), j = Math.Floor(y), u = x - i, v = y - j;
        (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
        return (Drawn(i, j) * (1 - u) + Drawn(i + 1, j) * u) * (1 - v) + (Drawn(i, j + 1) * (1 - u) + Drawn(i + 1, j + 1) * u) * v;
    }

    private static double Drawn(double i, double j)
    {
        uint h = unchecked((uint)(int)i * 0x8da6b343u + (uint)(int)j * 0xd8163841u);
        h ^= h >> 13;
        h = unchecked(h * 0x9e3779b1u);
        h ^= h >> 16;
        return (h & 0xffffffu) / 16777215.0;
    }

    // The heights in alpha of one texture, from 0 to 1, at all its sizes.
    private sealed class Heights
    {
        private readonly byte[][] sizes;
        private readonly int side;
        public double Middle { get; }

        public Heights(Image image)
        {
            side = image.GetWidth();
            byte[] data = image.GetData();
            sizes = new byte[image.GetMipmapCount() + 1][];
            for (int k = 0; k < sizes.Length; k++)
            {
                sizes[k] = new byte[(side >> k) * (side >> k)];
                long at = image.GetMipmapOffset(k);
                for (int i = 0; i < sizes[k].Length; i++) sizes[k][i] = data[at + 4 * i + 3];
            }
            Middle = sizes[^1][0] / 255.0;
        }

        // Step is the distance between corners as a share of the texture. Smaller things than that would only make the corners jump.
        public double Read(double u, double v, double step)
        {
            int k = (int)Math.Clamp(Math.Ceiling(Math.Log2(step * side)), 0, sizes.Length - 1), wide = side >> k;
            (u, v) = (u * wide - 0.5, v * wide - 0.5);
            double left = Math.Floor(u), low = Math.Floor(v);
            (u, v) = (u - left, v - low);
            int i = (int)left & wide - 1, j = (int)low & wide - 1, right = i + 1 & wide - 1, up = j + 1 & wide - 1;
            var all = sizes[k];
            double below = all[j * wide + i] * (1 - u) + all[j * wide + right] * u, above = all[up * wide + i] * (1 - u) + all[up * wide + right] * u;
            return (below * (1 - v) + above * v) / 255;
        }
    }
}
