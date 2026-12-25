using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// Track as clients draw it. A bare path lies on the plain.
public readonly record struct BuiltTrack(RailPath Path, long StartHeightMm = 0, long EndHeightMm = 0)
{
    public static implicit operator BuiltTrack(RailPath path) => new(path);
    // Height of the rails in metres.
    public double Height(long mm) => (StartHeightMm + (EndHeightMm - StartHeightMm) * ((double)mm / Path.LengthMm)) / 1000;
    public double Slope => (EndHeightMm - StartHeightMm) / (double)Path.LengthMm;
}

// Dug tells whether somebody moved earth here.
public readonly record struct Shaped(double Height, double Bare, bool Dug);

// The land as it looks around track, with cuttings and banks. The rules of the game never read it. They use the natural land.
public sealed class Earthworks(Relief land, ImmutableArray<BuiltTrack> built)
{
    // The ground is level this far from the middle of track. Then it leans until it meets the land, and after Steep metres
    // it becomes a wall, so that it always meets the land within Reach.
    private const double Shoulder = 4, Lean = 0.8, Steep = 10, Wall = 20;
    public const double Reach = Shoulder + Steep + 4;
    public Relief Land { get; } = land;
    private readonly Erosion erosion = new(land);

    public bool Near(double x, double y, double radius)
    {
        foreach (var track in built) if (track.Path.Within(x, y, radius)) return true;
        return false;
    }

    public Shaped At(double x, double y) => At(x, y, out _, out _);

    public Shaped At(double x, double y, out Gully large, out Gully small)
    {
        var natural = Land.At(x, y);
        (large, small) = (default, default);
        if (natural.Rock)
        {
            double t = Math.Min(1, (natural.Bare - 1) / 0.3), share = t * t * (3 - 2 * t);
            double shape = Land.Exact(x, y) + erosion.Carve(x, y, out large, out small);
            natural = natural with { Height = natural.Height + (Math.Max(0, shape) - natural.Height) * share };
            large = new(large.Across * share, large.Down * share);
            small = new(small.Across * share, small.Down * share);
        }
        if (Land.IsFlat || Closest(x, y) is not var (track, mm, distance)) return new(natural.Height, natural.Bare, false);
        double gap = Math.Max(0, distance - Shoulder), room = gap * Lean + Math.Max(0, gap - Steep) * Wall, rail = track.Height(mm);
        double height = Math.Clamp(natural.Height, rail - room, rail + room);
        return new(height, natural.Bare, Math.Abs(height - natural.Height) > 0.3);
    }

    private (BuiltTrack Track, long Mm, double Distance)? Closest(double x, double y)
    {
        (BuiltTrack, long, double)? best = null;
        double limit = Reach;
        foreach (var track in built)
        {
            if (!track.Path.Within(x, y, limit)) continue;
            var (mm, distance) = track.Path.Nearest(x, y);
            if (distance <= limit) (best, limit) = ((track, mm, distance), distance);
        }
        return best;
    }

    // First place where a line that leads down from (x, y, height) meets the ground. Runs is how far it moves sideways for
    // every metre down.
    public (double X, double Y) Hit(double x, double y, double height, double runX, double runY)
    {
        double above = height, below = 0;
        for (double h = height; h > 0; h = Math.Max(0, h - 1))
        {
            if (At(x + (height - h) * runX, y + (height - h) * runY).Height >= h) { below = h; break; }
            above = h;
        }
        for (int i = 0; i < 12; i++)
        {
            double h = (above + below) / 2;
            if (At(x + (height - h) * runX, y + (height - h) * runY).Height >= h) below = h; else above = h;
        }
        return (x + (height - below) * runX, y + (height - below) * runY);
    }
}

// A corner of the drawn land. The normal is that of the smooth land. Foot is how deep the place lies below its
// surroundings, from 0 to 1.
public readonly record struct LandCorner(double X, double Y, double Height, double NormalX, double NormalY, double Bare, bool Dug, double Foot, Gully Large, Gully Small);

// Triangles of one square window of raised land. Flat land has none, because clients draw it as one plane.
public sealed class LandMesh
{
    private const int Cell = Relief.Cell;
    private readonly Earthworks ground;
    private readonly Window window;
    public List<LandCorner> Corners { get; } = [];
    // Three numbers for each triangle, counterclockwise seen from above.
    public List<int> Triangles { get; } = [];
    public double Top { get; private set; }

    // Edges of the window must lie on corners of the land. Rock has a corner every so many metres, 1, 2, 4 or 8. Squares near
    // track have one every metre.
    public LandMesh(Earthworks ground, Window w, int rock = 2)
    {
        (this.ground, window) = (ground, w);
        if (ground.Land.IsFlat) return;
        var land = ground.Land;
        var known = new Dictionary<(int, int), int>();

        for (int y = w.Bottom; y < w.Top; y += Cell)
        for (int x = w.Left; x < w.Right; x += Cell)
        {
            LandPoint a = Corner(x, y), b = Corner(x + Cell, y), c = Corner(x, y + Cell), d = Corner(x + Cell, y + Cell);
            bool stone = a.Rock || b.Rock || c.Rock || d.Rock;
            // Squares near track are divided, so that cuttings and banks have their shape.
            int part = ground.Near(x + Cell / 2, y + Cell / 2, Earthworks.Reach + Cell * 0.7072) ? 1 : stone ? rock : Cell;
            if (part == Cell && a.Height + b.Height + c.Height + d.Height == 0) continue;
            bool rising = Relief.Rising(a.Height, b.Height, c.Height, d.Height);
            for (int v = 0; v < Cell; v += part)
            for (int u = 0; u < Cell; u += part)
            {
                int p = Put(x + u, y + v), q = Put(x + u + part, y + v), r = Put(x + u, y + v + part), s = Put(x + u + part, y + v + part);
                // Small squares of rock have their own best cut.
                bool cut = stone && part < Cell ? Relief.Rising(Corners[p].Height, Corners[q].Height, Corners[r].Height, Corners[s].Height) : rising;
                if (cut) { Add(p, q, s); Add(p, s, r); } else { Add(p, q, r); Add(q, s, r); }
            }
        }

        LandPoint Corner(int x, int y) => land.Corner(x >> 3, y >> 3);
        int Put(int x, int y)
        {
            if (known.TryGetValue((x, y), out int at)) return at;
            var here = ground.At(x, y, out var large, out var small);
            double height = here.Height;
            // Meets squares with longer edges without a gap.
            int dx = x & (rock - 1), dy = y & (rock - 1);
            if (here.Bare > 1 && x % Cell == 0 && dy != 0) height = High(x, y - dy) + (High(x, y - dy + rock) - High(x, y - dy)) * dy / rock;
            if (here.Bare > 1 && y % Cell == 0 && dx != 0) height = High(x - dx, y) + (High(x - dx + rock, y) - High(x - dx, y)) * dx / rock;
            var (sx, sy) = Slope(x, y);
            if (here.Bare > 1)
            {
                double share = Math.Min(1, (here.Bare - 1) / 0.25);
                var (fx, fy) = Lean(x, y, 2);
                (sx, sy) = (sx + (fx - sx) * share, sy + (fy - sy) * share);
            }
            Top = Math.Max(Top, height);
            Corners.Add(new(x, y, height, -sx, -sy, here.Bare, here.Dug, Foot(x, y), large, small));
            return known[(x, y)] = Corners.Count - 1;
        }
        void Add(int a, int b, int c)
        {
            if (Corners[a].Height > 0 || Corners[b].Height > 0 || Corners[c].Height > 0) Triangles.AddRange([a, b, c]);
        }
        // Blended from the four corners around, so that divided squares fit their neighbours.
        (double, double) Slope(int x, int y)
        {
            int i = x >> 3, j = y >> 3;
            double u = (x & 7) / 8d, v = (y & 7) / 8d;
            var (ax, ay) = Gradient(i, j);
            if (u == 0 && v == 0) return (ax, ay);
            var (bx, by) = Gradient(i + 1, j);
            var (cx, cy) = Gradient(i, j + 1);
            var (dx, dy) = Gradient(i + 1, j + 1);
            return ((ax * (1 - u) + bx * u) * (1 - v) + (cx * (1 - u) + dx * u) * v, (ay * (1 - u) + by * u) * (1 - v) + (cy * (1 - u) + dy * u) * v);
        }
        (double, double) Gradient(int i, int j) =>
            ((land.Corner(i + 1, j).Height - land.Corner(i - 1, j).Height) / (2 * Cell), (land.Corner(i, j + 1).Height - land.Corner(i, j - 1).Height) / (2 * Cell));
        double Foot(int x, int y)
        {
            int i = x >> 3, j = y >> 3;
            double u = (x & 7) / 8d, v = (y & 7) / 8d;
            return u == 0 && v == 0 ? Depth(i, j) : (Depth(i, j) * (1 - u) + Depth(i + 1, j) * u) * (1 - v) + (Depth(i, j + 1) * (1 - u) + Depth(i + 1, j + 1) * u) * v;
        }
        double Depth(int i, int j)
        {
            double here = land.Corner(i, j).Height, sum = 0;
            foreach (var (a, b) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (1, 1), (-1, 1), (1, -1), (-1, -1) }) sum += Math.Max(0, land.Corner(i + a, j + b).Height - here);
            return Math.Min(1, sum / 72);
        }
    }

    // Heights on even metres are used several times.
    private const int Margin = 8;
    private double[]? heights;
    private double High(int x, int y)
    {
        int row = (window.Right - window.Left + 2 * Margin) / 2 + 1, i = (x - window.Left + Margin) / 2, j = (y - window.Bottom + Margin) / 2;
        if ((x & 1) != 0 || (y & 1) != 0 || i < 0 || j < 0 || i >= row || j >= row) return ground.At(x, y).Height;
        if (heights == null) Array.Fill(heights = new double[row * row], double.NaN);
        ref double known = ref heights[j * row + i];
        return double.IsNaN(known) ? known = ground.At(x, y).Height : known;
    }
    private (double X, double Y) Lean(int x, int y, int by) => ((High(x + by, y) - High(x - by, y)) / (2 * by), (High(x, y + by) - High(x, y - by)) / (2 * by));
}
