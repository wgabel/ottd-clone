using Transport.World;

namespace Transport.Presentation;

// Triangles of one square window of raised land for views from very high above, with a corner only every Step metres. It asks
// for no other heights, so a wide view costs no more than a close one. Track is not dug into it.
public sealed class WideLand
{
    public List<LandCorner> Corners { get; } = [];
    // Three numbers for each triangle, counterclockwise seen from above.
    public List<int> Triangles { get; } = [];
    public double Top { get; }
    public double Low { get; }

    // Edges of the window and the step are multiples of the distance between corners of the land.
    public WideLand(Relief land, Window w, int step)
    {
        if (land.IsFlat) return;
        int side = (w.Right - w.Left) / step + 1, wide = side + 2;
        var heights = new double[wide * ((w.Top - w.Bottom) / step + 3)];
        for (int k = 0; k < heights.Length; k++)
            heights[k] = land.Alone((w.Left + (k % wide - 1L) * step) / Relief.Cell, (w.Bottom + (k / wide - 1L) * step) / Relief.Cell);

        var known = new int[heights.Length];
        for (int j = 1; j + 2 < heights.Length / wide; j++)
        for (int i = 1; i < side; i++)
        {
            int a = j * wide + i, b = a + 1, c = a + wide, d = c + 1;
            if (heights[a] == 0 && heights[b] == 0 && heights[c] == 0 && heights[d] == 0) continue;
            int p = Put(a), q = Put(b), r = Put(c), s = Put(d);
            Triangles.AddRange(Relief.Rising(heights[a], heights[b], heights[c], heights[d]) ? [p, q, s, p, s, r] : [p, q, r, q, s, r]);
        }

        // Numbers of the corners made so far, counted from 1.
        int Put(int k)
        {
            if (known[k] > 0) return known[k] - 1;
            double here = heights[k], dx = (heights[k + 1] - heights[k - 1]) / (2 * step), dy = (heights[k + wide] - heights[k - wide]) / (2 * step), deep = 0;
            foreach (int near in (ReadOnlySpan<int>)[1, -1, wide, -wide, wide + 1, wide - 1, 1 - wide, -1 - wide]) deep += Math.Max(0, heights[k + near] - here);
            // As steep a hollow counts as deep as in LandMesh, which looks 14 m around.
            double foot = Math.Min(1, deep * 14 / (72 * 1.2 * step));
            double x = w.Left + (k % wide - 1) * step, y = w.Bottom + (k / wide - 1) * step;
            Corners.Add(new(x, y, here, -dx, -dy, land.Bareness(x, y, here, dx, dy), false, foot, default, default, land.Scorch(x, y), land.Cratered(x, y), land.Rocks(x, y), land.Dark(x, y)));
            return (known[k] = Corners.Count) - 1;
        }
        foreach (double h in heights) (Top, Low) = (Math.Max(Top, h), Math.Min(Low, h));
    }
}
