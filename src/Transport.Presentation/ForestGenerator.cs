using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// A round forest that somebody put on the map. All others come from the maps of the world.
public readonly record struct Forest(int X, int Y, int Radius, uint Seed, int Density, Thing Species);
public readonly record struct Tree(int X, int Y, int Height, int Rotation, Thing Species, byte Tint);
// A round place that something else fills, such as an actor. Nothing decorative stands on it.
public readonly record struct Site(int X, int Y, int Radius)
{
    public bool Holds(double x, double y) => (x - X) * (x - X) + (y - Y) * (y - Y) < (double)Radius * Radius;
}
public sealed record ScenerySnapshot(uint Seed, int Version, ImmutableArray<Forest> Planted, ImmutableArray<Corridor> Tracks)
{
    public ImmutableArray<BuiltTrack> Built { get; init; } = [];
    public Surroundings Places { get; init; } = Surroundings.None;
    public ImmutableArray<Site> Sites => Places.Sites;
    public RailPath? Alignment { get; init; }
    public double Setback { get; init; } = 8;
    // Nothing grows on rock and in lakes.
    public LandShape Land { get; init; }
    internal Relief Relief(Relief? known) => known ?? new(Seed, Land);
}

public static class Vegetation
{
    public static bool Excludes(this Corridor track, Tree tree) =>
        track.Kind != Structure.Tunnel &&
        (track.Kind != Structure.Bridge || tree.Height >= track.Clearance) &&
        track.Contains(tree.X, tree.Y);
}

public static class ForestGenerator
{
    public const int Version = 6;
    const int Step = 6;

    static uint Mix(uint v)
    {
        unchecked
        {
            v ^= v >> 16;
            v *= 0x7feb352d;
            v ^= v >> 15;
            v *= 0x846ca68b;
            return v ^ (v >> 16);
        }
    }

    static uint At(uint seed, long x, long y) =>
        Mix(Mix(seed ^ unchecked((uint)x)) ^ unchecked((uint)y));

    static long Floor(long x, int size) => x / size - (x % size < 0 ? 1 : 0);

    public static IEnumerable<Tree> Sample(ScenerySnapshot world, Window w, Relief? relief = null)
    {
        relief = world.Relief(relief);
        if (world.Version != Version) throw new NotSupportedException("Unsupported world generator version.");
        if (w.Left >= w.Right || w.Bottom >= w.Top) throw new ArgumentException("Empty window.");
        var forests = world.Planted.Where(f =>
            (long)f.X + f.Radius >= w.Left && (long)f.X - f.Radius < w.Right &&
            (long)f.Y + f.Radius >= w.Bottom && (long)f.Y - f.Radius < w.Top).ToArray();
        var tracks = world.Tracks.Where(c =>
            (long)Math.Min(c.X1,c.X2) - c.HalfWidth < w.Right &&
            (long)Math.Max(c.X1,c.X2) + c.HalfWidth >= w.Left &&
            (long)Math.Min(c.Y1,c.Y2) - c.HalfWidth < w.Top &&
            (long)Math.Max(c.Y1,c.Y2) + c.HalfWidth >= w.Bottom).ToArray();

        // One globally jittered candidate per cell. Planted forests come first, then the rules decide.
        for (long j = Floor(w.Bottom, Step); j * Step < w.Top; j++)
        for (long i = Floor(w.Left, Step); i * Step < w.Right; i++)
        {
            uint key = At(world.Seed ^ 0x917bac13u, i, j);
            long x = i * Step + Mix(key ^ 1) % Step;
            long y = j * Step + Mix(key ^ 2) % Step;
            if (x < w.Left || y < w.Bottom || x >= w.Right || y >= w.Top) continue;

            uint variant = key;
            Thing? species = null;
            // How deep in a forest it is, from 0 to 1.
            double deep = 0;
            foreach (var f in forests)
            {
                long dx = x - f.X, dy = y - f.Y;
                if (Math.Abs(dx) > f.Radius || Math.Abs(dy) > f.Radius) continue;
                uint own = Mix(key ^ f.Seed);
                if (own % 100 >= f.Density) continue;
                long radius = f.Radius * (80L + At(f.Seed, Floor(x, 32), Floor(y, 32)) % 21) / 100;
                if (dx * dx + dy * dy > radius * radius) continue;
                // A few trees are dead.
                (variant, species) = (own, Mix(own ^ 6) % 19 == 0 ? Thing.DeadTree : f.Species);
                deep = Math.Min(1, (radius - Math.Sqrt(dx * dx + dy * dy)) / 40);
                break;
            }
            if (species == null)
            {
                var here = Planting.Look(world.Seed, relief, x, y);
                var (land, share) = Planting.At(relief, here);
                species = Planting.Pick(Planting.Trees, land.Trees, land.Kept, share, here, Mix(key ^ 6) / 4294967296.0);
                if (species != null) deep = Planting.Forest(here, land, share);
            }
            if (species is not { } kind || relief.At(x, y) is var spot && (!spot.Usable || relief.Shift(x, y) != 0 || !Planting.Holds(relief, x, y, spot, Mix(key ^ 8) / 4294967296.0, out double size))) continue;
            var tree = new Tree((int)x, (int)y, Math.Max(2, (int)Math.Round(size * Planting.TreeHeight(world.Seed, x, y, deep, Mix(variant ^ 3) / 4294967296.0))), (int)(Mix(variant ^ 4) % 360), kind, (byte)Mix(variant ^ 5));
            if (tracks.Any(track => track.Excludes(tree)) || world.Built.Any(t => t.Path.Within(x, y, world.Setback)) || world.Sites.Any(s => s.Holds(x, y)) || world.Places.Cleared(x, y, Mix(key ^ 7)) || world.Places.OnRoad(x, y, OldRoads.Trees) ||
                world.Alignment?.Within(x, y, world.Setback) == true) continue;
            yield return tree;
        }
    }
}
