using System.Numerics;
using System.Runtime.Intrinsics;

namespace Transport.World;

// The sliders of folded and branching ridges in the noise node lab, see tools/noise-lab/FORMAT.md. Drop and Side are heights lost over one Scale.
// Only branching ridges have the last two. Summit says how fast main ridges get lower on the way from their summit, and Uneven, from 0 to 1, how
// much chance changes branches.
public sealed record FoldedShape(uint Seed, int Levels, double Scale, double Wind, double Drop, double More, double Side, double Round, double Summit = 0,
    double Uneven = 0);

// Ridges that branch, without looking for the nearest line. Lines are parallel at first. The land between two of them is folded in the middle, so
// that both sides see the same, and gets parallel lines of its own that lean away from the parent. This goes on for every level. Everything that
// differs by chance belongs to the land between two lines. It may jump at a line, because the line itself is the highest there. So land has no
// steps, every place takes the same short time and nothing is kept.
//
// The same formula is in tools/noise-lab/index.html and, for light, in DetailShader.cs. Four places are worked out at once. Whole numbers are in the
// lower half of each of the four parts of a vector, and only that half counts.
public sealed class FoldedRidges(FoldedShape shape)
{
    public const double Finer = 1.9;
    // The map is bent once, in so many sizes. Each is so many times finer and weaker than the last.
    public const int Bends = 6;
    public const double FirstBend = 0.75, FinerBend = 2.03, BendShare = 1.6, WeakerBend = 0.45;
    private const uint Golden = 0x9E3779B9;
    private static readonly double diagonal = Math.Sqrt(0.5);
    private readonly uint key = Noise.Mix(shape.Seed);

    public FoldedShape Shape => shape;
    public uint Key(int bend) => unchecked(key + (uint)bend);

    // How many levels of branches are wide enough to show. Main lines always count.
    public int Shown(double finest)
    {
        int count = 1;
        for (double wide = shape.Scale / Finer; count < shape.Levels && wide >= finest; wide /= Finer) count++;
        return count;
    }

    // How many bends count then. Branches read those of their own size, and narrower ones could not be seen.
    public int Bent(int shown) => shown == shape.Levels ? Bends : Math.Min(Bends, shown + 1);

    public double At(double x, double y, double finest, double fine, double strength) =>
        Four(Vector256.Create(x), Vector256.Create(y), Shown(finest), fine, strength)[0];

    public void All(ReadOnlySpan<double> x, ReadOnlySpan<double> y, double finest, double fine, double strength, Span<double> into)
    {
        int shown = Shown(finest), k = 0;
        for (; k <= x.Length - 4; k += 4) Four(Vector256.Create(x[k..]), Vector256.Create(y[k..]), shown, fine, strength).CopyTo(into[k..]);
        for (; k < x.Length; k++) into[k] = Four(Vector256.Create(x[k]), Vector256.Create(y[k]), shown, fine, strength)[0];
    }

    private Vector256<double> Four(Vector256<double> placeX, Vector256<double> placeY, int shown, double fine, double strength)
    {
        Vector256<double> x = placeX / shape.Scale, y = placeY / shape.Scale, a = x, u = y, one = Vector256<double>.One, half = one * 0.5;
        Span<Vector256<double>> bendX = stackalloc Vector256<double>[Bends], bendY = stackalloc Vector256<double>[Bends];
        int bends = Bent(shown);
        double high = shape.Wind * BendShare, far = FirstBend;
        for (int o = 0; o < bends; o++, high *= WeakerBend, far *= FinerBend)
        {
            (bendX[o], bendY[o]) = Both(Key(o), x * far, y * far);
            a += bendX[o] * high;
            u += bendY[o] * high;
        }
        double side = shape.Side, round = shape.Round * 0.06, drop = shape.Drop, size = 1 / Finer;
        Vector256<double> n = Vector256.Floor(u), d = Near(u - n), top = Vector256.Create(0.87) + bendX[0] * 0.15, fall = Vector256<double>.Zero;
        var random = Vector256.Create((ulong)key).AsUInt32();
        var best = Line(top, d, top * top * top * round);
        for (int l = 1; l < shown; l++, size /= Finer, drop *= shape.More)
        {
            random = Mix(random + Whole(n) * Golden + Vector256.Create((uint)l));
            Vector256<double> r1 = Share(random, 0), r2 = Share(random, 10), r3 = Share(random, 20), cos = Vector256.Create(0.35) + r1 * 0.35,
                sin = Vector256.Sqrt(one - cos * cos), gap = sin * size * (Vector256.Create(0.8) + r3 * 0.4);
            if (l == 1) a ^= (random.AsUInt64() << 32).AsDouble() & Vector256.Create(-0.0);
            a += r2 * size;
            // A branch gets lower with the distance from its parent, which is its length times the sine of the angle between them.
            Vector256<double> own = (Vector256.Create(0.7) + r3 * 0.6) * drop, uneven = bendY[Math.Min(l, Bends - 1)] * 0.25,
                lost = Vector256.Min(Vector256.Create(side * 0.95), Vector256.Max(own * 0.1,
                    Vector256.Max(own * 0.15, (own - fall * cos) / sin) * (one + uneven * 1.2))),
                across = a * sin - d * cos, g = gap / Finer, spurLost = lost, moved = r1;
            // Spurs of every smaller size grow from the same parent. They fall faster and fill the slope before the larger branches begin. Long
            // ones fall faster still, so that they are below the slope before they stop.
            double spur = size / Finer;
            for (int j = l + 1; j < shown && Vector256.LessThanAny(d, g * 6); j++, g /= Finer, spur /= Finer)
            {
                spurLost += (Vector256.Create(side) - spurLost) * 0.3;
                moved *= 7.13;
                moved -= Vector256.Floor(moved);
                Vector256<double> rest = (Vector256.Create(side) - spurLost) * (one - uneven),
                    crest = top - (Vector256.Create(side) - rest) * d - rest * 3 * Vector256.Max(Vector256<double>.Zero, d - g * 4);
                var counts = Vector256.LessThan(d, g * 6) & Vector256.GreaterThan(crest, best);
                if (counts == Vector256<double>.Zero) continue;
                var t = across / g + moved + bendX[Math.Min(j + 1, Bends - 1)] * 0.48;
                best = Higher(best, Vector256.ConditionalSelect(counts, crest - Near(t - Vector256.Floor(t)) * side * g, best), spur);
            }
            // All further lines are lower than this one.
            top -= lost * d;
            if (Vector256.LessThanOrEqualAll(top, best)) break;
            fall = own;
            u = across / gap;
            a = a * cos + d * sin;
            n = Vector256.Floor(u);
            d = Near(u - n) * gap;
            var above = Vector256.Max(Vector256<double>.Zero, top);
            best = Higher(best, Line(top, d, above * above * above * (round * size)), size);
        }
        return Vector256.Max(Vector256<double>.Zero, best);

        // How far the next whole number is, for the part behind the point.
        Vector256<double> Near(Vector256<double> part) => Vector256.Min(part, one - part);
        Vector256<double> Line(Vector256<double> top, Vector256<double> d, Vector256<double> w) => top - (Vector256.Sqrt(d * d + w * w) - w) * side;
        // Branches that the land of games does not have can be stronger or weaker.
        Vector256<double> Higher(Vector256<double> low, Vector256<double> high, double size) => size * shape.Scale < fine && strength != 1
            ? low + Vector256.Max(Vector256<double>.Zero, high - low) * strength : Vector256.Max(low, high);
    }

    // Two Perlin noises from one grid of random numbers.
    private static (Vector256<double> X, Vector256<double> Y) Both(uint key, Vector256<double> x, Vector256<double> y)
    {
        Vector256<double> l = Vector256.Floor(x), b = Vector256.Floor(y), u = x - l, v = y - b, one = Vector256<double>.One, u1 = u - one, v1 = v - one,
            s = Ease(u), t = Ease(v);
        Vector256<uint> column = Whole(l), row = Whole(b), keys = Vector256.Create(key), next = Vector256<uint>.One, p = Mix(keys ^ column),
            q = Mix(keys ^ (column + next)), g = Mix(p + row), h = Mix(q + row), i = Mix(p + row + next), j = Mix(q + row + next);
        Vector256<double> wide = Vector256.Create(1.5), up = wide * t, low = wide - up, d = up * s, c = up - d, e = low * s, f = low - e;
        return (Read(0), Read(3));

        Vector256<double> Read(int bits) => f * Lean(g, bits, u, v) + e * Lean(h, bits, u1, v) + c * Lean(i, bits, u, v1) + d * Lean(j, bits, u1, v1);
    }

    private static Vector256<double> Ease(Vector256<double> t) => t * t * t * (t * (t * 6 - Vector256.Create(15.0)) + Vector256.Create(10.0));

    // Along one of eight directions, which three bits choose: 1, -1 along x, 1, -1 along y, and then the four diagonals.
    private static Vector256<double> Lean(Vector256<uint> random, int bits, Vector256<double> u, Vector256<double> v)
    {
        var all = random.AsUInt64();
        Vector256<ulong> sign = Vector256.Create(1UL << 63), first = all << (63 - bits) & sign, second = all << (62 - bits) & sign,
            third = all << (61 - bits) & sign;
        var straight = Vector256.ConditionalSelect(Vector256.Equals(second, Vector256<ulong>.Zero).AsDouble(), u, v) ^ first.AsDouble();
        var slanted = ((u ^ second.AsDouble()) + (v ^ first.AsDouble())) * diagonal;
        return Vector256.ConditionalSelect(Vector256.Equals(third, Vector256<ulong>.Zero).AsDouble(), straight, slanted);
    }

    private static Vector256<uint> Mix(Vector256<uint> v)
    {
        v = (v ^ v >> 16) * 0x7feb352d;
        v = (v ^ v >> 15) * 0x846ca68b;
        return v ^ v >> 16;
    }

    // A whole number as 32 bits. Adding this large number moves it into the lowest ones.
    private static Vector256<uint> Whole(Vector256<double> v) => (v + Vector256.Create(6755399441055744.0)).AsUInt32();

    // Ten bits as a number from 0 to 1.
    private static Vector256<double> Share(Vector256<uint> random, int from)
    {
        const double large = 4503599627370496;
        var bits = (random >> from).AsUInt64() & Vector256.Create(1023UL);
        return ((bits | Vector256.Create(BitConverter.DoubleToUInt64Bits(large))).AsDouble() - Vector256.Create(large)) / 1023;
    }
}
