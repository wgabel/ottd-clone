using Transport.World;

namespace Transport.Presentation;

// How water carved a place. The direction (Across, Down) turns once between two gullies of the same size. Down is largest at
// the bottom of a gully and smallest on the ridge beside it. Across is zero at both. Both are zero where nothing is carved.
public readonly record struct Gully(double Across, double Down);

// Gullies in bare rock, for pictures only. They run down the slope, and small ones run into large ones. Nothing flows here:
// it is a formula of the place, so tiles need not know each other. The idea comes from the erosion filter of Clay John, Felix
// Westin and Rune Skovbo Johansen, https://blog.runevision.com/2026/03/fast-and-gorgeous-erosion-filter.html. The code is our own.
public sealed class Erosion(Relief land)
{
    // Distance between the gullies in metres and how deep they are.
    private static readonly (double Size, double Depth)[] sizes = [(42, 12), (20, 6), (9.5, 2.6)];

    // Metres to add to the height of rock, with the gullies of the two larger sizes.
    public double Carve(double x, double y, out Gully large, out Gully small)
    {
        (large, small) = (default, default);
        var (sx, sy, crest) = Around(x, y);
        double steep = Math.Sqrt(sx * sx + sy * sy), sum = 0;
        if (steep < 1e-6) return 0;
        // Small gullies must not cut the summits, ridges and beds of what is larger. Much is how freely a place can be carved,
        // and where it cannot, it gets the height of what is there: 1 on a summit or ridge and -1 in a valley or bed.
        double much = Ease(steep / 0.75), there = crest;
        // Only the direction counts. Land is rounded near summits, but it will not be once it is carved.
        (sx, sy) = (sx / steep * 0.8, sy / steep * 0.8);
        // Water never runs quite straight.
        double wx = x + 3.5 * Math.Sin(y / 8 + 2 * Math.Sin(x / 31)), wy = y + 3.5 * Math.Sin(x / 9 + 2 * Math.Sin(y / 27));
        for (int i = 0; i < sizes.Length; i++)
        {
            var (size, depth) = sizes[i];
            double l = Math.Sqrt(sx * sx + sy * sy) + 1e-9, ax = -sy / l, ay = sx / l;
            var (across, down) = Wave(wx / size, wy / size, ax, ay, (uint)i);
            // Blended stripes are weak where they do not fit together. Most get their full strength back.
            double strength = Math.Sqrt(across * across + down * down), full = Math.Min(1, strength * 2) / Math.Max(strength, 1e-6);
            // A sharp bed between rounded ridges.
            double side = Math.Abs(Math.Atan2(across, down)) / Math.PI, rise = (2 * Math.Sin(side * Math.PI / 2) - 1) * strength * full;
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

    // Rise of the land over a wide distance, so that gullies do not turn at every small bump. Crest is 1 on summits and -1 in
    // valleys.
    private (double X, double Y, double Crest) Around(double x, double y)
    {
        const int cell = Relief.Cell, wide = 2, far = 4;
        double a = Math.Floor(x / cell), b = Math.Floor(y / cell), u = x / cell - a, v = y / cell - b;
        long i = (long)a, j = (long)b;
        var (p, q, r, s) = (At(i, j), At(i + 1, j), At(i, j + 1), At(i + 1, j + 1));
        double Mix(double p, double q, double r, double s) => (p * (1 - u) + q * u) * (1 - v) + (r * (1 - u) + s * u) * v;
        return (Mix(p.X, q.X, r.X, s.X), Mix(p.Y, q.Y, r.Y, s.Y), Mix(p.Crest, q.Crest, r.Crest, s.Crest));

        double High(long i, long j) => land.Corner(i, j).Height;
        (double X, double Y, double Crest) At(long i, long j) =>
            ((High(i + wide, j) - High(i - wide, j)) / (2 * wide * cell), (High(i, j + wide) - High(i, j - wide)) / (2 * wide * cell),
            Math.Clamp((High(i, j) - (High(i + far, j) + High(i - far, j) + High(i, j + far) + High(i, j - far)) / 4) / 14, -1, 1));
    }
}
