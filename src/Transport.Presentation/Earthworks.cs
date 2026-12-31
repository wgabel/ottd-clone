using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// Track as clients draw it. A bare path lies on the plain. Without rails it is only a strip of level ground without plants. On a bridge it
// leaves the land below as it is.
public readonly record struct BuiltTrack(RailPath Path, long StartHeightMm = 0, long EndHeightMm = 0, bool Rails = true, bool Bridge = false)
{
    public static implicit operator BuiltTrack(RailPath path) => new(path);
    // Places between both ends where the slope changes.
    public ImmutableArray<HeightPoint> Bends { get => field.IsDefault ? [] : field; init; }
    public bool OnPlain => StartHeightMm == 0 && EndHeightMm == 0 && Bends.All(b => b.HeightMm == 0);
    // Height of the rails in metres.
    public double Height(long mm)
    {
        var (from, to) = HeightPoint.Around(StartHeightMm, EndHeightMm, Path.LengthMm, Bends, mm);
        return (from.HeightMm + (to.HeightMm - from.HeightMm) * ((mm - from.AtMm) / (double)(to.AtMm - from.AtMm))) / 1000;
    }
    public double SlopeAt(long mm)
    {
        var (from, to) = HeightPoint.Around(StartHeightMm, EndHeightMm, Path.LengthMm, Bends, mm);
        return (to.HeightMm - from.HeightMm) / (double)(to.AtMm - from.AtMm);
    }
}

// Dug tells whether this is the bare earth of a cutting, a bank or a wall, and Stepped whether it belongs to the terraces of a place.
public readonly record struct Shaped(double Height, double Bare, bool Dug, bool Stepped = false);

// The land as it looks around track and places, with cuttings, banks and terraces. The rules of the game never read it. They use
// the land that the player has shaped, which looks like any other land.
// Only one thread may use an instance.
public sealed class Earthworks(Relief land, ImmutableArray<BuiltTrack> tracks, GullyRecipe? gullies = null, Surroundings? places = null)
{
    private readonly ImmutableArray<BuiltTrack> built = tracks.Any(t => t.Bridge) ? [.. tracks.Where(t => !t.Bridge)] : tracks;
    // Whether nothing here rises or sinks, neither the land nor track on it.
    public bool IsFlat { get; } = land.IsFlat && tracks.All(t => t.Bridge || t.OnPlain);
    // The ground is level this far from the middle of track. Then it leans until it meets the land, and after Steep metres
    // it becomes a wall, so that it always meets the land within Reach. A cutting 12 m deep needs no wall.
    private const double Shoulder = 4, Lean = 0.8, Steep = 15, Wall = 20;
    public const double Reach = Shoulder + Steep + 4;
    // How far away track can still change the picture, because rocks of cliffs keep away from it.
    public const double Notice = CliffLand.Clear;
    public CliffLand Cliffs { get; } = new(land, tracks.Any(t => t.Bridge) ? [.. tracks.Where(t => !t.Bridge)] : tracks);
    public Relief Land { get; } = land;
    // Gullies would tear the low walls of a crater and the edges of a chasm apart, so both have none.
    // Neither do ravines, where rocks stand.
    private readonly Erosion erosion = new(land, gullies);
    private Erosion? smooth;
    private readonly Terraces? terraces = places == null || places.Plots.IsEmpty ? null : new(places);
    public bool Stepped(double x, double y, double radius) => terraces?.Near(x, y, radius) == true;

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
            double t = Math.Min(1, (natural.Bare - 1) / 0.3), share = t * t * (3 - 2 * t) * Math.Max(0, 1 - Math.Abs(Land.Fall(x, y)) / 3);
            double shape = (Land.Cratered(x, y) || Land.Dark(x, y) > 0 ? smooth ??= new(Land, GullyRecipe.Game with { Gullies = false }) : erosion).Height(x, y, out large, out small);
            natural = natural with { Height = natural.Height + (Math.Max(Math.Min(0, natural.Height), shape) - natural.Height) * share };
            large = new(large.Across * share, large.Down * share);
            small = new(small.Across * share, small.Down * share);
        }
        if (!natural.Water && Land.Fall(x, y) != 0) natural = natural with { Height = Cliffs.Height(x, y, natural.Height) };
        if (IsFlat) return new(natural.Height, natural.Bare, false);
        var (wall, stepped) = (false, false);
        if (terraces != null && !natural.Rock && !natural.Water)
        {
            (double raised, wall, stepped) = terraces.At(x, y, natural);
            natural = natural with { Height = raised };
        }
        if (Closest(x, y) is not var (track, mm, distance)) return new(natural.Height, natural.Bare, wall, stepped);
        double gap = Math.Max(0, distance - Shoulder), room = gap * Lean + Math.Max(0, gap - Steep) * Wall, rail = track.Height(mm);
        double height = Math.Clamp(natural.Height, rail - room, rail + room);
        return new(height, natural.Bare, wall || Math.Abs(height - natural.Height) > 0.3, stepped);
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
        double low = Land.Lowest, above = height, below = low;
        // Far above the ground larger steps are enough, also beside cliffs.
        for (double h = height, step; h > low; h = Math.Max(low, h - step))
        {
            double ground = At(x + (height - h) * runX, y + (height - h) * runY).Height;
            if (ground >= h) { below = h; break; }
            above = h;
            step = Math.Max(1, (h - ground) / 6);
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
// surroundings and Scorch how burnt it is, both from 0 to 1. Crater tells that the place is no mountain.
// Dark is how far down a chasm it lies, from 0 to 1.
public readonly record struct LandCorner(double X, double Y, double Height, double NormalX, double NormalY, double Bare, bool Dug, double Foot, Gully Large, Gully Small, double Scorch, bool Crater, RockMix Rocks, double Dark);

// Triangles of one square window of raised land. Flat land has none, because clients draw it as one plane.
public sealed class LandMesh
{
    private const int Cell = Relief.Cell;
    private readonly Earthworks ground;
    private static readonly (int, int)[] around = [(2, 0), (-2, 0), (0, 2), (0, -2), (1, 1), (-1, 1), (1, -1), (-1, -1)];
    private readonly Window window;
    public List<LandCorner> Corners { get; } = [];
    // Three numbers for each triangle, counterclockwise seen from above.
    public List<int> Triangles { get; } = [];
    // The rest of the window, level with the plain. Only where hollows can be, because there clients draw the plain farther
    // away, and what lies under level ground must stay hidden.
    public List<int> Level { get; } = [];
    public double Top { get; private set; }
    public double Low { get; private set; }

    // Edges of the window must lie on corners of the land. Rock has a corner every so many metres, 1, 2, 4 or 8. Squares near
    // track have one every metre, and terraces are divided like rock.
    public LandMesh(Earthworks ground, Window w, int rock = 2)
    {
        (this.ground, window) = (ground, w);
        if (ground.IsFlat) return;
        var land = ground.Land;
        // Slope and depth at every corner of the land here.
        int wide = (w.Right - w.Left) / Cell + 2;
        var facts = new (double X, double Y, double Foot)[wide * ((w.Top - w.Bottom) / Cell + 2)];
        for (int k = 0; k < facts.Length; k++)
        {
            int i = (w.Left >> 3) + k % wide, j = (w.Bottom >> 3) + k / wide;
            var (gx, gy) = Gradient(i, j);
            facts[k] = (gx, gy, Depth(i, j));
        }
        // Numbers of the corners made so far, counted from 1. Only squares near track have more than those in the array.
        int row = (w.Right - w.Left) / rock + 1;
        var known = new int[row * ((w.Top - w.Bottom) / rock + 1)];
        var close = new Dictionary<(int, int), int>();

        for (int y = w.Bottom; y < w.Top; y += Cell)
        for (int x = w.Left, open = x; x < w.Right; x += Cell)
        {
            if (x == w.Left) open = x;
            bool cliffs = land.Torn(x + Cell / 2, y + Cell / 2, Cell) && ground.Cliffs.Crosses(x, y);
            LandPoint a = Corner(x, y), b = Corner(x + Cell, y), c = Corner(x, y + Cell), d = Corner(x + Cell, y + Cell);
            bool stone = a.Rock || b.Rock || c.Rock || d.Rock;
            // Squares near track are divided, so that cuttings and banks have their shape.
            int part = ground.Near(x + Cell / 2, y + Cell / 2, Earthworks.Reach + Cell * 0.7072) ? 1 : stone || cliffs || ground.Stepped(x + Cell / 2, y + Cell / 2, Cell * 0.7072) ? rock : Cell;
            bool level = part == Cell && a.Height == 0 && b.Height == 0 && c.Height == 0 && d.Height == 0;
            // Level squares in a row are one.
            int end = level ? x + Cell : x;
            if ((!level || end == w.Right) && land.Lowest < 0 && end > open)
            {
                int p = Put(open, y), q = Put(end, y), r = Put(open, y + Cell), s = Put(end, y + Cell);
                Level.AddRange([p, q, r, q, s, r]);
            }
            if (level) continue;
            open = x + Cell;
            bool rising = Relief.Rising(a.Height, b.Height, c.Height, d.Height);
            for (int v = 0; v < Cell; v += part)
            for (int u = 0; u < Cell; u += part)
            {
                int p = Put(x + u, y + v), q = Put(x + u + part, y + v), r = Put(x + u, y + v + part), s = Put(x + u + part, y + v + part);
                // Small squares have their own best cut.
                bool cut = part < Cell ? Relief.Rising(Corners[p].Height, Corners[q].Height, Corners[r].Height, Corners[s].Height) : rising;
                if (cut) { Add(p, q, s); Add(p, s, r); } else { Add(p, q, r); Add(q, s, r); }
            }
        }

        LandPoint Corner(int x, int y) => land.Corner(x >> 3, y >> 3);
        int Put(int x, int y)
        {
            bool usual = ((x - w.Left) & (rock - 1)) == 0 && ((y - w.Bottom) & (rock - 1)) == 0;
            int slot = usual ? (y - w.Bottom) / rock * row + (x - w.Left) / rock : 0;
            if (usual ? known[slot] is var at && at > 0 : close.TryGetValue((x, y), out at)) return at - 1;
            var here = ground.At(x, y, out var large, out var small);
            double height = here.Height;
            // Meets squares with longer edges without a gap.
            int dx = x & (rock - 1), dy = y & (rock - 1);
            double cliff = land.Fall(x, y) == 0 ? 0 : ground.Cliffs.Much(x, y);
            bool fine = here.Bare > 1 || here.Stepped || cliff > 0;
            if (fine && x % Cell == 0 && dy != 0) height = High(x, y - dy) + (High(x, y - dy + rock) - High(x, y - dy)) * dy / rock;
            if (fine && y % Cell == 0 && dx != 0) height = High(x - dx, y) + (High(x - dx + rock, y) - High(x - dx, y)) * dx / rock;
            var (sx, sy, foot) = Facts(x, y);
            if (fine)
            {
                double share = here.Stepped ? 1 : Math.Min(1, Math.Max((here.Bare - 1) / 0.25, cliff));
                var (fx, fy) = Lean(x, y, rock);
                (sx, sy) = (sx + (fx - sx) * share, sy + (fy - sy) * share);
            }
            (Top, Low) = (Math.Max(Top, height), Math.Min(Low, height));
            Corners.Add(new(x, y, height, -sx, -sy, here.Bare, here.Dug, foot, large, small, land.Scorch(x, y), land.Cratered(x, y), land.Rocks(x, y), land.Dark(x, y)));
            if (usual) known[slot] = Corners.Count; else close[(x, y)] = Corners.Count;
            return Corners.Count - 1;
        }
        void Add(int a, int b, int c)
        {
            if (Corners[a].Height != 0 || Corners[b].Height != 0 || Corners[c].Height != 0) Triangles.AddRange([a, b, c]);
            else if (land.Lowest < 0) Level.AddRange([a, b, c]);
        }
        // Blended from the four corners around, so that divided squares fit their neighbours.
        (double X, double Y, double Foot) Facts(int x, int y)
        {
            int k = ((y - w.Bottom) >> 3) * wide + ((x - w.Left) >> 3);
            double u = (x & 7) / 8d, v = (y & 7) / 8d;
            if (u == 0 && v == 0) return facts[k];
            var (a, b, c, d) = (facts[k], facts[k + 1], facts[k + wide], facts[k + wide + 1]);
            double Mix(double a, double b, double c, double d) => (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v;
            return (Mix(a.X, b.X, c.X, d.X), Mix(a.Y, b.Y, c.Y, d.Y), Mix(a.Foot, b.Foot, c.Foot, d.Foot));
        }
        (double, double) Gradient(int i, int j) =>
            ((land.Corner(i + 1, j).Height - land.Corner(i - 1, j).Height) / (2 * Cell), (land.Corner(i, j + 1).Height - land.Corner(i, j - 1).Height) / (2 * Cell));
        double Depth(int i, int j)
        {
            double here = land.Corner(i, j).Height, sum = 0;
            foreach (var (a, b) in around) sum += Math.Max(0, land.Corner(i + a, j + b).Height - here);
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
