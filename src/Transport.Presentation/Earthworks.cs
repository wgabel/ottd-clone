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

    public bool Near(double x, double y, double radius)
    {
        foreach (var track in built) if (track.Path.Within(x, y, radius)) return true;
        return false;
    }

    public Shaped At(double x, double y)
    {
        var natural = Land.At(x, y);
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
public readonly record struct LandCorner(double X, double Y, double Height, double NormalX, double NormalY, double Bare, bool Dug, double Foot);

// A fold between two faces of rock, for a pen stroke. Bend is the cosine between their normals.
public readonly record struct Fold((double X, double Y, double Height) A, (double X, double Y, double Height) B,
    (double X, double Y, double Up) Left, (double X, double Y, double Up) Right, double Bend);

// Triangles of one square window of raised land. Flat land has none, because clients draw it as one plane.
public sealed class LandMesh
{
    private const int Cell = Relief.Cell, Fine = 8;
    public List<LandCorner> Corners { get; } = [];
    // Three numbers for each triangle, counterclockwise seen from above.
    public List<int> Triangles { get; } = [];
    public List<Fold> Folds { get; } = [];
    public double Top { get; private set; }

    // Edges of the window must lie on corners of the land.
    public LandMesh(Earthworks ground, Window w)
    {
        if (ground.Land.IsFlat) return;
        var land = ground.Land;
        long left = w.Left / Cell, low = w.Bottom / Cell;
        int wide = (w.Right - w.Left) / Cell, deep = (w.Top - w.Bottom) / Cell;
        var known = new Dictionary<(long, long), int>();

        for (long j = low; j < low + deep; j++)
        for (long i = left; i < left + wide; i++)
        {
            double a = land.Corner(i, j).Height, b = land.Corner(i + 1, j).Height, c = land.Corner(i, j + 1).Height, d = land.Corner(i + 1, j + 1).Height;
            // Squares near track are divided, so that cuttings and banks have their shape.
            int parts = ground.Near((i + 0.5) * Cell, (j + 0.5) * Cell, Earthworks.Reach + Cell * 0.7072) ? Fine : 1;
            if (parts == 1 && a + b + c + d == 0) continue;
            bool rising = Relief.Rising(a, b, c, d);
            for (int v = 0; v < parts; v++)
            for (int u = 0; u < parts; u++)
            {
                int step = Fine / parts;
                long x = i * Fine + u * step, y = j * Fine + v * step;
                int p = Put(x, y), q = Put(x + step, y), r = Put(x, y + step), s = Put(x + step, y + step);
                if (rising) { Add(p, q, s); Add(p, s, r); } else { Add(p, q, r); Add(q, s, r); }
            }
        }
        Bend(ground, left, low, wide, deep);

        // Numbers count eighths of a cell.
        int Put(long x, long y)
        {
            if (known.TryGetValue((x, y), out int at)) return at;
            double px = x * (double)Cell / Fine, py = y * (double)Cell / Fine;
            var here = ground.At(px, py);
            var (nx, ny) = Slope(x / (double)Fine, y / (double)Fine);
            Top = Math.Max(Top, here.Height);
            Corners.Add(new(px, py, here.Height, nx, ny, here.Bare, here.Dug, Foot((long)Math.Floor(x / (double)Fine), (long)Math.Floor(y / (double)Fine))));
            return known[(x, y)] = Corners.Count - 1;
        }
        void Add(int a, int b, int c)
        {
            if (Corners[a].Height > 0 || Corners[b].Height > 0 || Corners[c].Height > 0) Triangles.AddRange([a, b, c]);
        }
        // Blended from the four corners around, so that divided squares fit their neighbours.
        (double, double) Slope(double x, double y)
        {
            long i = (long)Math.Floor(x), j = (long)Math.Floor(y);
            double u = x - i, v = y - j;
            var (ax, ay) = Gradient(i, j);
            if (u == 0 && v == 0) return (-ax, -ay);
            var (bx, by) = Gradient(i + 1, j);
            var (cx, cy) = Gradient(i, j + 1);
            var (dx, dy) = Gradient(i + 1, j + 1);
            return (-((ax * (1 - u) + bx * u) * (1 - v) + (cx * (1 - u) + dx * u) * v), -((ay * (1 - u) + by * u) * (1 - v) + (cy * (1 - u) + dy * u) * v));
        }
        (double, double) Gradient(long i, long j) =>
            ((land.Corner(i + 1, j).Height - land.Corner(i - 1, j).Height) / (2 * Cell), (land.Corner(i, j + 1).Height - land.Corner(i, j - 1).Height) / (2 * Cell));
        double Foot(long i, long j)
        {
            double here = land.Corner(i, j).Height, sum = 0;
            foreach (var (a, b) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (1, 1), (-1, 1), (1, -1), (-1, -1) }) sum += Math.Max(0, land.Corner(i + a, j + b).Height - here);
            return Math.Min(1, sum / 72);
        }
    }

    // Finds hard folds between faces of rock and joins them into longer strokes where they go on straight.
    private void Bend(Earthworks ground, long left, long low, int wide, int deep)
    {
        var land = ground.Land;
        // One more square on every side. A fold belongs to the window that holds its first corner.
        var faces = new Dictionary<((long, long), (long, long)), (double X, double Y, double Up, bool Rock)>();
        var hard = new List<((long I, long J) A, (long I, long J) B, Fold Fold)>();
        for (long j = low - 1; j <= low + deep; j++)
        for (long i = left - 1; i <= left + wide; i++)
        {
            LandPoint a = land.Corner(i, j), b = land.Corner(i + 1, j), c = land.Corner(i, j + 1), d = land.Corner(i + 1, j + 1);
            if (a.Bare + b.Bare + c.Bare + d.Bare < 0.5) continue;
            if (Relief.Rising(a.Height, b.Height, c.Height, d.Height)) { Face((i, j), (i + 1, j), (i + 1, j + 1)); Face((i, j), (i + 1, j + 1), (i, j + 1)); }
            else { Face((i, j), (i + 1, j), (i, j + 1)); Face((i + 1, j), (i + 1, j + 1), (i, j + 1)); }
        }
        var at = new Dictionary<(long, long), List<int>>();
        for (int k = 0; k < hard.Count; k++)
            foreach (var end in new[] { hard[k].A, hard[k].B })
                if (at.TryGetValue(end, out var list)) list.Add(k); else at.Add(end, [k]);
        var used = new bool[hard.Count];
        foreach (int k in Enumerable.Range(0, hard.Count).OrderBy(k => hard[k].Fold.Bend).ThenBy(k => k).ToArray())
        {
            if (used[k]) continue;
            used[k] = true;
            var ends = new[] { hard[k].A, hard[k].B };
            // Strokes have uneven lengths, the same ones every time.
            int more = (int)((ends[0].I * 7 + ends[0].J * 13 + ends[1].I * 5 & 0x7fffffff) % 4);
            for (int side = 0; side < 2; side++)
                while (more > 0)
                {
                    var (tip, back) = (Place(ends[side]), Place(ends[1 - side]));
                    int next = -1;
                    double fit = 0.8;
                    foreach (int n in at[ends[side]])
                    {
                        if (used[n]) continue;
                        var far = Place(hard[n].A == ends[side] ? hard[n].B : hard[n].A);
                        double cos = Cosine(tip.X - back.X, tip.Y - back.Y, tip.Height - back.Height, far.X - tip.X, far.Y - tip.Y, far.Height - tip.Height);
                        if (cos > fit) (fit, next) = (cos, n);
                    }
                    if (next < 0) break;
                    used[next] = true;
                    ends[side] = hard[next].A == ends[side] ? hard[next].B : hard[next].A;
                    more--;
                }
            Folds.Add(hard[k].Fold with { A = Place(ends[0]), B = Place(ends[1]) });
        }

        (double X, double Y, double Height) Place((long I, long J) p) => (p.I * Cell, p.J * Cell, land.Corner(p.I, p.J).Height);
        static double Cosine(double ax, double ay, double az, double bx, double by, double bz) =>
            (ax * bx + ay * by + az * bz) / Math.Sqrt((ax * ax + ay * ay + az * az) * (bx * bx + by * by + bz * bz));

        void Face((long I, long J) a, (long I, long J) b, (long I, long J) c)
        {
            var (p, q, r) = (Place(a), Place(b), Place(c));
            double ux = q.X - p.X, uy = q.Y - p.Y, uz = q.Height - p.Height, vx = r.X - p.X, vy = r.Y - p.Y, vz = r.Height - p.Height;
            double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx, l = Math.Sqrt(x * x + y * y + z * z);
            bool rock = land.Corner(a.I, a.J).Bare + land.Corner(b.I, b.J).Bare + land.Corner(c.I, c.J).Bare > 3;
            var face = (X: x / l, Y: y / l, Up: z / l, Rock: rock);
            foreach (var (from, to) in new[] { (a, b), (b, c), (c, a) })
            {
                var key = from.CompareTo(to) < 0 ? (from, to) : (to, from);
                if (!faces.Remove(key, out var other)) { faces.Add(key, face); continue; }
                double bend = face.X * other.X + face.Y * other.Y + face.Up * other.Up;
                var (first, last) = key;
                if (!(face.Rock || other.Rock) || bend > 0.9 || first.Item1 < left || first.Item1 >= left + wide || first.Item2 < low || first.Item2 >= low + deep) continue;
                var (one, two) = (Place(first), Place(last));
                if (ground.At(one.X, one.Y).Dug || ground.At(two.X, two.Y).Dug) continue;
                hard.Add((first, last, new(one, two, (face.X, face.Y, face.Up), (other.X, other.Y, other.Up), bend)));
            }
        }
    }
}
