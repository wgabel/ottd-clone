using Transport.World;

namespace Transport.Presentation;

// How water carved a place. The direction (Across, Down) turns once between two gullies of the same size. Down is largest at
// the bottom of a gully and smallest on the ridge beside it. Across is zero at both. Both are zero where nothing is carved.
public readonly record struct Gully(double Across, double Down);

// How gullies look, in metres. The values here are those of the game and only the mountain workshop tries others.
public sealed record GullyRecipe
{
    public static readonly GullyRecipe Game = new();
    // Without gullies rock is a smooth surface.
    public bool Gullies { get; init; } = true;
    // Distance between the gullies of three sizes and how deep they are.
    public double LargeSize { get; init; } = 42;
    public double LargeDepth { get; init; } = 3.5;
    public double MediumSize { get; init; } = 20;
    public double MediumDepth { get; init; } = 6;
    public double SmallSize { get; init; } = 9.5;
    public double SmallDepth { get; init; } = 2.6;
    // How far they bend to the sides on the way down.
    public double Wander { get; init; } = 3.5;

    internal (double Size, double Depth)[] Sizes => Gullies ? [(LargeSize, LargeDepth), (MediumSize, MediumDepth), (SmallSize, SmallDepth)] : [];
}

// Gullies in bare rock, for pictures only. They run down the slope, and small ones run into large ones. Nothing flows here:
// it is a formula of the place, so tiles need not know each other. The idea comes from the erosion filter of Clay John, Felix
// Westin and Rune Skovbo Johansen, https://blog.runevision.com/2026/03/fast-and-gorgeous-erosion-filter.html. The code is our own.
public sealed class Erosion(Relief land, GullyRecipe? recipe = null)
{
    // Distance between the gullies in metres and how deep they are.
    private readonly (double Size, double Depth)[] sizes = (recipe ?? GullyRecipe.Game).Sizes;
    private readonly double wander = (recipe ?? GullyRecipe.Game).Wander;

    // What is needed to draw one square of the land: the heights of 16 corners in and around it and the slopes at its own four.
    private sealed record Square(long I, long J, double[] Heights, Corner P, Corner Q, Corner R, Corner S);
    // Rise of the land over a wide distance, so that gullies do not turn at every small bump. Crest is 1 on summits and -1 in
    // valleys.
    private readonly record struct Corner(double X, double Y, double Crest);
    // Squares used lately. A new one replaces an old one in the same place. Only one thread may use an instance.
    private const int Side = 64;
    private readonly Square?[] squares = new Square?[Side * Side];

    // Height of carved rock in metres, with the gullies of the two larger sizes. A smooth surface through the corners of the
    // land gives the large shape. Asking the maps for every point would take many times longer.
    public double Height(double x, double y, out Gully large, out Gully small)
    {
        (large, small) = (default, default);
        double a = Math.Floor(x / Relief.Cell), b = Math.Floor(y / Relief.Cell), u = x / Relief.Cell - a, v = y / Relief.Cell - b;
        var at = At((long)a, (long)b);
        double Mix(double p, double q, double r, double s) => (p * (1 - u) + q * u) * (1 - v) + (r * (1 - u) + s * u) * v;
        double sx = Mix(at.P.X, at.Q.X, at.R.X, at.S.X), sy = Mix(at.P.Y, at.Q.Y, at.R.Y, at.S.Y), crest = Mix(at.P.Crest, at.Q.Crest, at.R.Crest, at.S.Crest);
        double steep = Math.Sqrt(sx * sx + sy * sy);
        var h = at.Heights;
        double sum = Curve(Curve(h[0], h[1], h[2], h[3], u), Curve(h[4], h[5], h[6], h[7], u), Curve(h[8], h[9], h[10], h[11], u), Curve(h[12], h[13], h[14], h[15], u), v);
        if (steep < 1e-6) return sum;
        // Small gullies must not cut the summits, ridges and beds of what is larger. Much is how freely a place can be carved,
        // and where it cannot, it gets the height of what is there: 1 on a summit or ridge and -1 in a valley or bed.
        double much = Ease(steep / 0.75), there = crest;
        // Only the direction counts. Land is rounded near summits, but it will not be once it is carved.
        (sx, sy) = (sx / steep * 0.8, sy / steep * 0.8);
        // Water never runs quite straight.
        double wx = x + wander * Math.Sin(y / 8 + 2 * Math.Sin(x / 31)), wy = y + wander * Math.Sin(x / 9 + 2 * Math.Sin(y / 27));
        for (int i = 0; i < sizes.Length; i++)
        {
            var (size, depth) = sizes[i];
            double l = Math.Sqrt(sx * sx + sy * sy) + 1e-9, ax = -sy / l, ay = sx / l;
            var (across, down) = Wave(wx / size, wy / size, ax, ay, (uint)i);
            // Blended stripes are weak where they do not fit together. Most get their full strength back.
            double strength = Math.Sqrt(across * across + down * down), full = Math.Min(1, strength * 2) / Math.Max(strength, 1e-6);
            // A sharp bed between rounded ridges. The root is the sine of half the turn from the bed.
            double rise = (2 * Math.Sqrt(Math.Max(0, 1 - down / Math.Max(strength, 1e-6)) / 2) - 1) * strength * full;
            (across, down) = (across * full, down * full);
            var here = new Gully(across * much, down * much);
            if (i == 0) large = here; else if (i == 1) small = here;
            there += (rise - there) * much;
            sum += depth * (there * 0.5 - 0.15);
            // Smaller gullies meet larger ones at an angle, as if the sides were flat from the ridge to the bed. The direction
            // jumps at both, but there nothing smaller is carved.
            double lean = Math.Sign(across) * depth * 2.4 / size;
            (sx, sy) = (sx + ax * lean, sy + ay * lean);
            much = (1 - (1 - much) * Math.Sqrt(1 - much)) * Ease(Math.Abs(across) * 1.2);
        }
        return sum;
    }

    // Grows from 0 to 1, quickly at first.
    private static double Ease(double t) => t >= 1 ? 1 : 1 - (1 - t) * (1 - t);

    // Stripes along the slope around random points, blended. Where they do not fit together a gully ends or splits.
    private static (double Across, double Down) Wave(double x, double y, double ax, double ay, uint key)
    {
        double i = Math.Floor(x), j = Math.Floor(y), a = 0, d = 0, all = 0;
        for (int v = -1; v <= 1; v++)
        for (int u = -1; u <= 1; u++)
        {
            uint own = Mix(Mix((uint)(int)(i + u) + key * 7919 + 0x3c6ef372) ^ (uint)(int)(j + v));
            double px = x - i - u - 0.2 - 0.6 * (own & 0xffff) / 65536.0, py = y - j - v - 0.2 - 0.6 * (own >> 16) / 65536.0;
            double w = 1 - (px * px + py * py) / 1.44;
            if (w <= 0) continue;
            w *= w;
            var (sin, cos) = Math.SinCos((px * ax + py * ay) * Math.Tau);
            (a, d, all) = (a + sin * w, d + cos * w, all + w);
        }
        return all > 0 ? (a / all, d / all) : (0, 0);
    }

    private static uint Mix(uint v)
    {
        v = (v ^ (v >> 16)) * 0x7feb352d;
        v = (v ^ (v >> 15)) * 0x846ca68b;
        return v ^ (v >> 16);
    }

    // Passes through b at 0 and c at 1, without a fold at either.
    private static double Curve(double a, double b, double c, double d, double t) =>
        b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));

    private Square At(long i, long j)
    {
        ref var slot = ref squares[(j & (Side - 1)) * Side + (i & (Side - 1))];
        if (slot is { } known && known.I == i && known.J == j) return known;
        var heights = new double[16];
        for (int k = 0; k < 16; k++) heights[k] = High(i + k % 4 - 1, j + k / 4 - 1);
        return slot = new(i, j, heights, Slope(i, j), Slope(i + 1, j), Slope(i, j + 1), Slope(i + 1, j + 1));
    }

    private double High(long i, long j) => land.Corner(i, j).Height;

    private Corner Slope(long i, long j)
    {
        const int wide = 2, far = 4, across = 2 * wide * Relief.Cell;
        return new((High(i + wide, j) - High(i - wide, j)) / across, (High(i, j + wide) - High(i, j - wide)) / across,
            Math.Clamp((High(i, j) - (High(i + far, j) + High(i - far, j) + High(i, j + far) + High(i, j - far)) / 4) / 14, -1, 1));
    }
}
