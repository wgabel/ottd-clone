using Transport.World;

namespace Transport.Presentation;

public readonly record struct Plant(double X, double Y, double Size, int Rotation, Thing Kind);

// Decorative grass, reeds, ferns and stones. Every candidate depends only on the seed and its own cell, so any window gives the
// same plants.
public static class Undergrowth
{
    const int Step = 5;
    // Leaves room for the ballast.
    const double Setback = 3.6;

    static uint Mix(uint v)
    {
        unchecked
        {
            v = (v ^ v >> 15) * 0x2c1b3c6d;
            v = (v ^ v >> 12) * 0x297a2d39;
            return v ^ v >> 15;
        }
    }

    static uint At(uint seed, long x, long y) => Mix(Mix(seed ^ unchecked((uint)x)) + unchecked((uint)y));
    static double Unit(uint v) => Mix(v) / 4294967296.0;

    public static IEnumerable<Plant> Sample(ScenerySnapshot world, Window w, Surface? ground = null, Relief? relief = null)
    {
        relief = world.Relief(relief);
        ground ??= Surface.Around(world.Seed, relief, w);
        uint seed = world.Seed ^ 0x51d7a3b9u;
        for (long j = (long)Math.Floor((double)w.Bottom / Step); j * Step < w.Top; j++)
        for (long i = (long)Math.Floor((double)w.Left / Step); i * Step < w.Right; i++)
        {
            uint key = At(seed, i, j);
            double x = (i + Unit(key ^ 1)) * Step, y = (j + Unit(key ^ 2)) * Step;
            if (x < w.Left || y < w.Bottom || x >= w.Right || y >= w.Top) continue;
            var (land, share) = Planting.At(world.Seed, relief, x, y);
            if (Planting.Pick(Planting.Undergrowth, land.Plants, land.Kept, share, world.Seed, x, y, Unit(key ^ 3)) is not { } kind) continue;
            // Only stones lie on bare earth and concrete.
            if (kind != Thing.Stone && ground.At(x, y).Kind != Ground.Grass) continue;
            if (!relief.At(x, y).Usable) continue;
            if (world.Built.Any(t => t.Path.Within(x, y, Setback)) || world.Sites.Any(s => s.Holds(x, y)) || world.Alignment?.Within(x, y, Setback) == true) continue;
            yield return new(x, y, 0.7 + 0.8 * Unit(key ^ 4), (int)(Mix(key ^ 5) % 360), kind);
        }
    }
}
