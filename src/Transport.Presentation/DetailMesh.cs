using Transport.World;

namespace Transport.Presentation;

// A corner of a tile, with the height and slope of its own level. The old ones are those of the coarser level at the same place.
public readonly record struct DetailCorner(double Height, double SlopeX, double SlopeY, double OldHeight, double OldSlopeX, double OldSlopeY);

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

    public static double Size(int level) => Side * DetailLand.Spacing(level);

    public DetailMesh(DetailLand land, int level, int x, int y)
    {
        double step = DetailLand.Spacing(level), left = x * Size(level), low = y * Size(level);
        var own = Sample(land, level, left, low, step, Side);
        // The coarser level has a corner at every second one of these.
        var old = level == 0 ? null : Sample(land, level - 1, left, low, 2 * step, Side / 2);
        for (int k = 0; k < Corners.Length; k++)
        {
            var (height, slopeX, slopeY) = own[k];
            var (oldHeight, oldX, oldY) = old == null ? own[k] : Between(old, k % Row, k / Row);
            Corners[k] = new(height, slopeX, slopeY, oldHeight, oldX, oldY);
        }
        Top = Corners.Max(c => Math.Max(c.Height, c.OldHeight));
        Low = Corners.Min(c => Math.Min(c.Height, c.OldHeight));
        Stray = level > DetailLand.Rules ? Away(land, left, low, step) : 0;
    }

    // The coarser surface at a corner of this level. Corners between two old ones lie on the edge or the cut that joins them.
    private static (double Height, double SlopeX, double SlopeY) Between((double Height, double SlopeX, double SlopeY)[] old, int i, int j)
    {
        const int row = Side / 2 + 1;
        var (a, b) = (old[j / 2 * row + i / 2], old[(j + 1) / 2 * row + (i + 1) / 2]);
        return ((a.Height + b.Height) / 2, (a.SlopeX + b.SlopeX) / 2, (a.SlopeY + b.SlopeY) / 2);
    }

    // Heights and slopes of a square of corners at one level.
    private static (double Height, double SlopeX, double SlopeY)[] Sample(DetailLand land, int level, double left, double low, double step, int side)
    {
        // One more corner on every side tells how steep the border is.
        int wide = side + 3, row = side + 1;
        var heights = new double[wide * wide];
        for (int k = 0; k < heights.Length; k++) heights[k] = land.Height(left + (k % wide - 1) * step, low + (k / wide - 1) * step, level);
        var all = new (double, double, double)[row * row];
        for (int k = 0; k < all.Length; k++)
        {
            int at = (k / row + 1) * wide + k % row + 1;
            all[k] = (heights[at], (heights[at + 1] - heights[at - 1]) / (2 * step), (heights[at + wide] - heights[at - wide]) / (2 * step));
        }
        return all;
    }

    private double Away(DetailLand land, double left, double low, double step)
    {
        double cell = DetailLand.Spacing(DetailLand.Rules);
        // Small tiles lie inside one square of that land.
        int side = Math.Max(1, (int)(Side * step / cell)), row = side + 1;
        double x0 = Math.Floor(left / cell) * cell, y0 = Math.Floor(low / cell) * cell;
        var rules = new double[row * row];
        for (int k = 0; k < rules.Length; k++) rules[k] = land.Height(x0 + k % row * cell, y0 + k / row * cell, DetailLand.Rules);
        double most = 0;
        for (int k = 0; k < Corners.Length; k++)
        {
            double x = (left - x0 + k % Row * step) / cell, y = (low - y0 + k / Row * step) / cell;
            int i = Math.Min(side - 1, (int)x), j = Math.Min(side - 1, (int)y), at = j * row + i;
            double u = x - i, v = y - j, p = rules[at], s = rules[at + row + 1];
            double height = u > v ? p + (rules[at + 1] - p) * u + (s - rules[at + 1]) * v : p + (rules[at + row] - p) * v + (s - rules[at + row]) * u;
            most = Math.Max(most, Math.Abs(Corners[k].Height - height));
        }
        return most;
    }
}
