namespace Transport.World;

// All distances are integer metres. Bounds include the lower edge only.
public readonly record struct Window(int Left, int Bottom, int Right, int Top);
public readonly record struct Forest(int X, int Y, int Radius, uint Seed, int Density, byte Species);
public readonly record struct Tree(int X, int Y, int Height, int Rotation, byte Species, byte Tint);
public sealed record WorldDefinition(uint Seed, int Version, Forest[] Planted, Corridor[] Tracks);

public enum Structure { Surface, Bridge, Tunnel }

public readonly record struct Corridor(int X1, int Y1, int X2, int Y2,
    int HalfWidth, Structure Kind, int Clearance = 0)
{
    // A capsule around the segment. Width includes the vegetation setback.
    public bool Excludes(Tree tree)
    {
        if (Kind == Structure.Tunnel || (Kind == Structure.Bridge && tree.Height < Clearance))
            return false;

        // Compare squared distances exactly. Rounding a projection can lose boundary trees.
        Int128 dx = (long)X2 - X1, dy = (long)Y2 - Y1;
        Int128 x = (long)tree.X - X1, y = (long)tree.Y - Y1;
        Int128 width2 = (Int128)HalfWidth * HalfWidth;
        Int128 along = x * dx + y * dy;
        if (along <= 0) return x * x + y * y <= width2;
        Int128 length2 = dx * dx + dy * dy;
        if (along >= length2)
            return (x - dx) * (x - dx) + (y - dy) * (y - dy) <= width2;

        // Twice the triangle area fits in 64 unsigned bits for any three int32 points.
        UInt128 cross = (UInt128)Int128.Abs(x * dy - y * dx);
        return cross * cross <= (UInt128)width2 * (UInt128)length2;
    }
}

public static class ForestGenerator
{
    const int Region = 512, MaxRadius = 220, Step = 6;

    // Fixed mixing constants are part of the v1 save contract.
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

    static IEnumerable<Forest> Nearby(WorldDefinition world, Window w)
    {
        foreach (var f in world.Planted)
            if ((long)f.X + f.Radius >= w.Left && (long)f.X - f.Radius < w.Right &&
                (long)f.Y + f.Radius >= w.Bottom && (long)f.Y - f.Radius < w.Top)
                yield return f;

        // Natural islands are reconstructed from a fixed global lattice, independent of view size.
        for (long j = Floor((long)w.Bottom - MaxRadius, Region); j <= Floor((long)w.Top + MaxRadius, Region); j++)
        for (long i = Floor((long)w.Left - MaxRadius, Region); i <= Floor((long)w.Right + MaxRadius, Region); i++)
        {
            uint key = At(world.Seed, i, j);
            if (key % 4 == 0) continue;
            long x = i * Region + Mix(key ^ 1) % Region;
            long y = j * Region + Mix(key ^ 2) % Region;
            if (x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue) continue;
            yield return new Forest((int)x, (int)y, 90 + (int)(Mix(key ^ 3) % 131),
                key, 55 + (int)(Mix(key ^ 4) % 41), (byte)(key >> 31));
        }
    }

    public static IEnumerable<Tree> Sample(WorldDefinition world, Window w)
    {
        if (world.Version != 1) throw new NotSupportedException("Unsupported world generator version.");
        if (w.Left >= w.Right || w.Bottom >= w.Top) throw new ArgumentException("Empty window.");
        var forests = Nearby(world, w).ToArray();
        if (forests.Length == 0) yield break;
        var tracks = world.Tracks.Where(c =>
            (long)Math.Min(c.X1,c.X2) - c.HalfWidth < w.Right &&
            (long)Math.Max(c.X1,c.X2) + c.HalfWidth >= w.Left &&
            (long)Math.Min(c.Y1,c.Y2) - c.HalfWidth < w.Top &&
            (long)Math.Max(c.Y1,c.Y2) + c.HalfWidth >= w.Bottom).ToArray();

        // One globally jittered candidate per cell. Overlapping islands share the candidate.
        for (long j = Floor(w.Bottom, Step); j * Step < w.Top; j++)
        for (long i = Floor(w.Left, Step); i * Step < w.Right; i++)
        {
            uint key = At(world.Seed ^ 0x917bac13u, i, j);
            long x = i * Step + Mix(key ^ 1) % Step;
            long y = j * Step + Mix(key ^ 2) % Step;
            if (x < w.Left || y < w.Bottom || x >= w.Right || y >= w.Top) continue;

            foreach (var f in forests)
            {
                long dx = x - f.X, dy = y - f.Y;
                if (Math.Abs(dx) > f.Radius || Math.Abs(dy) > f.Radius) continue;
                uint variant = Mix(key ^ f.Seed);
                if (variant % 100 >= f.Density) continue;
                long radius = f.Radius * (80L + At(f.Seed, Floor(x, 32), Floor(y, 32)) % 21) / 100;
                if (dx * dx + dy * dy > radius * radius) continue;
                var tree = new Tree((int)x, (int)y, 7 + (int)(Mix(variant ^ 3) % 15),
                    (int)(Mix(variant ^ 4) % 360), f.Species, (byte)Mix(variant ^ 5));
                bool hidden = false;
                foreach (var track in tracks)
                    if (track.Excludes(tree)) { hidden = true; break; }
                if (!hidden) yield return tree;
                break;
            }
        }
    }
}
