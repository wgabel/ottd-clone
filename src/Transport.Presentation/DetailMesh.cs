using Transport.World;

namespace Transport.Presentation;

// A corner of a tile, with the height and slope of its own level. The old ones are those of the coarser level at the same place. Steep tells how much
// the land rises on every metre, and decides where rock is. Levels finer than the land of games take it from there, so that no rock appears
// while the view comes closer. Rise is how far the textures lift the corner above that height.
public readonly record struct DetailCorner(double Height, double SlopeX, double SlopeY, double OldHeight, double OldSlopeX, double OldSlopeY,
    double Steep, double OldSteep, double Rise, double OldRise);

// A place on the land, for whoever lifts it. Step is the distance to the next corner.
public readonly record struct DetailSpot(double X, double Y, double Height, double SlopeX, double SlopeY, double Steep, double Step);

// The corners of one square tile of the detail lab, row by row. Every tile has the same number of them, whatever its level. A tile
// covers four of the next level, which begin at the same corners.
//
// Squares of all levels are cut from their lower left to their upper right corner. With all corners at their old heights, a tile has therefore
// exactly the surface of the coarser one.
public sealed class DetailMesh
{
    // Squares along a side.
    public const int Side = 16, Row = Side + 1;
    public DetailCorner[] Corners { get; } = new DetailCorner[Row * Row];
    public double Top { get; }
    public double Low { get; }
    // The most that this tile lies above or below the triangles with a corner every 8 m, in metres. 0 for levels that are not finer.
    public double Stray { get; }

    // How the land leans at places that stand closer than the corners, for light that shows folds which the triangles cannot. Four numbers of 16 bits
    // for each place: the slopes of this level in x and y, and those of the coarser one. Null if nobody asked for them.
    public const int Finer = 4, LeanRow = Side * Finer + 1;
    public byte[]? Leans { get; }

    public static double Size(int level) => Side * DetailLand.Spacing(level);

    public DetailMesh(DetailLand land, int level, int x, int y, Func<DetailSpot, double>? lift = null, bool shaded = false)
    {
        double step = DetailLand.Spacing(level), left = x * Size(level), low = y * Size(level);
        var own = Sample(land, level, left, low, step, Side);
        // The coarser level has a corner at every second one of these.
        var old = level == 0 ? null : Sample(land, level - 1, left, low, 2 * step, Side / 2);
        var rules = level > DetailLand.Rules ? new RuleLand(land, left, low, Side * step) : null;
        var rises = Rises(own, level, Side);
        var oldRises = old == null ? rises : Rises(old, level - 1, Side / 2);
        for (int k = 0; k < Corners.Length; k++)
        {
            var (height, slopeX, slopeY) = own[k];
            var (oldHeight, oldX, oldY) = old == null ? own[k] : Between(old, k % Row, k / Row);
            double cornerX = left + k % Row * step, cornerY = low + k / Row * step;
            double steep = rules?.Steep(cornerX, cornerY) ?? Math.Sqrt(slopeX * slopeX + slopeY * slopeY);
            Corners[k] = new(height, slopeX, slopeY, oldHeight, oldX, oldY, steep, rules == null ? Math.Sqrt(oldX * oldX + oldY * oldY) : steep,
                rises[k], old == null ? rises[k] : BetweenRises(oldRises, k % Row, k / Row));
            if (rules != null) Stray = Math.Max(Stray, Math.Abs(height + rises[k] - rules.Height(cornerX, cornerY)));
        }
        Top = Corners.Max(c => Math.Max(c.Height + c.Rise, c.OldHeight + c.OldRise));
        Low = Corners.Min(c => Math.Min(c.Height + c.Rise, c.OldHeight + c.OldRise));

        if (shaded) Leans = Lean(land, level, left, low, step);

        // Only levels finer than the land of games are lifted.
        double[] Rises((double Height, double SlopeX, double SlopeY)[] all, int at, int side)
        {
            var found = new double[all.Length];
            if (lift == null || at <= DetailLand.Rules) return found;
            double wide = DetailLand.Spacing(at);
            for (int k = 0; k < all.Length; k++)
            {
                double px = left + k % (side + 1) * wide, py = low + k / (side + 1) * wide;
                found[k] = lift(new(px, py, all[k].Height, all[k].SlopeX, all[k].SlopeY, rules!.Steep(px, py), wide));
            }
            return found;
        }
    }

    // The places have the distance of a level that is two finer, so that level tells what they can show.
    private static byte[] Lean(DetailLand land, int level, double left, double low, double step)
    {
        const int side = Side * Finer, coarse = side / 2 + 1;
        static int Two(int level) => Math.Min(level + 2, DetailLand.Levels - 1);
        var own = Sample(land, Two(level), left, low, step / Finer, side);
        var old = level == 0 ? null : Sample(land, Two(level - 1), left, low, 2 * step / Finer, side / 2);
        var all = new byte[own.Length * 8];
        for (int k = 0; k < own.Length; k++)
        {
            var (x, y) = (own[k].SlopeX, own[k].SlopeY);
            var (oldX, oldY) = (x, y);
            if (old != null)
            {
                int i = k % LeanRow, j = k / LeanRow, right = (i + 1) / 2, up = (j + 1) / 2;
                var (a, b, c, d) = (old[j / 2 * coarse + i / 2], old[j / 2 * coarse + right], old[up * coarse + i / 2], old[up * coarse + right]);
                (oldX, oldY) = ((a.SlopeX + b.SlopeX + c.SlopeX + d.SlopeX) / 4, (a.SlopeY + b.SlopeY + c.SlopeY + d.SlopeY) / 4);
            }
            Put(0, x);
            Put(1, y);
            Put(2, oldX);
            Put(3, oldY);
            void Put(int at, double value) => BitConverter.TryWriteBytes(all.AsSpan(k * 8 + at * 2), (Half)value);
        }
        return all;
    }

    // The coarser surface at a corner of this level. Corners between two old ones lie on the edge or the cut that joins them.
    private static (double Height, double SlopeX, double SlopeY) Between((double Height, double SlopeX, double SlopeY)[] old, int i, int j)
    {
        const int row = Side / 2 + 1;
        var (a, b) = (old[j / 2 * row + i / 2], old[(j + 1) / 2 * row + (i + 1) / 2]);
        return ((a.Height + b.Height) / 2, (a.SlopeX + b.SlopeX) / 2, (a.SlopeY + b.SlopeY) / 2);
    }

    private static double BetweenRises(double[] old, int i, int j)
    {
        const int row = Side / 2 + 1;
        return (old[j / 2 * row + i / 2] + old[(j + 1) / 2 * row + (i + 1) / 2]) / 2;
    }

    // Heights and slopes of a square of corners at one level.
    internal static (double Height, double SlopeX, double SlopeY)[] Sample(DetailLand land, int level, double left, double low, double step, int side)
    {
        // One more corner on every side tells how steep the border is.
        int wide = side + 3, row = side + 1;
        double[] x = new double[wide * wide], y = new double[x.Length];
        for (int k = 0; k < x.Length; k++) (x[k], y[k]) = (left + (k % wide - 1) * step, low + (k / wide - 1) * step);
        var heights = land.Heights(x, y, level);
        var all = new (double, double, double)[row * row];
        for (int k = 0; k < all.Length; k++)
        {
            int at = (k / row + 1) * wide + k % row + 1;
            all[k] = (heights[at], (heights[at + 1] - heights[at - 1]) / (2 * step), (heights[at + wide] - heights[at - wide]) / (2 * step));
        }
        return all;
    }
}

// The land with a corner every 8 m below one tile, as games have it.
internal sealed class RuleLand
{
    private static readonly double cell = DetailLand.Spacing(DetailLand.Rules);
    private readonly (double Height, double SlopeX, double SlopeY)[] corners;
    private readonly double left, low;
    private readonly int side;

    public RuleLand(DetailLand land, double left, double low, double size)
    {
        // Small tiles lie inside one square.
        side = Math.Max(1, (int)(size / cell));
        (this.left, this.low) = (Math.Floor(left / cell) * cell, Math.Floor(low / cell) * cell);
        corners = DetailMesh.Sample(land, DetailLand.Rules, this.left, this.low, cell, side);
    }

    // The square of a place, by its first corner, and where in it the place lies.
    private (int At, double U, double V) Find(double x, double y)
    {
        double a = (x - left) / cell, b = (y - low) / cell;
        int i = Math.Min(side - 1, (int)a), j = Math.Min(side - 1, (int)b);
        return (j * (side + 1) + i, a - i, b - j);
    }

    public double Height(double x, double y)
    {
        var (at, u, v) = Find(x, y);
        double p = corners[at].Height, q = corners[at + 1].Height, r = corners[at + side + 1].Height, s = corners[at + side + 2].Height;
        return u > v ? p + (q - p) * u + (s - q) * v : p + (r - p) * v + (s - r) * u;
    }

    public double Steep(double x, double y)
    {
        var (at, u, v) = Find(x, y);
        double Of(int k) => Math.Sqrt(corners[k].SlopeX * corners[k].SlopeX + corners[k].SlopeY * corners[k].SlopeY);
        return (Of(at) * (1 - u) + Of(at + 1) * u) * (1 - v) + (Of(at + side + 1) * (1 - u) + Of(at + side + 2) * u) * v;
    }
}
