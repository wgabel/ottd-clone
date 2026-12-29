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
            var here = Planting.Look(world.Seed, relief, x, y);
            var (land, share) = Planting.At(relief, here);
            if (Planting.Pick(Planting.Undergrowth, land.Plants, land.Kept, share, here, Unit(key ^ 3)) is not { } kind) continue;
            // Only stones lie on bare earth and concrete.
            if (kind != Thing.Stone && ground.At(x, y).Kind != Ground.Grass || world.Places.Cleared(x, y, Mix(key ^ 6)) || world.Places.OnRoad(x, y, OldRoads.Plants)) continue;
            if (!relief.At(x, y).Usable || relief.Shift(x, y) != 0) continue;
            if (world.Built.Any(t => t.Path.Within(x, y, Setback)) || world.Sites.Any(s => s.Holds(x, y)) || world.Alignment?.Within(x, y, Setback) == true) continue;
            yield return new(x, y, 0.7 + 0.8 * Unit(key ^ 4), (int)(Mix(key ^ 5) % 360), kind);
        }
    }

    // Reeds, irises and water lilies in lakes. They are only a look, like everything here.
    public static IEnumerable<Plant> InWater(ScenerySnapshot world, Window w, Relief? relief = null)
    {
        const int step = 3;
        var water = (relief = world.Relief(relief)).Water;
        if (water.IsDry) yield break;
        uint seed = world.Seed ^ 0x3c6ef372u;
        for (long j = (long)Math.Floor((double)w.Bottom / step); j * step < w.Top; j++)
        for (long i = (long)Math.Floor((double)w.Left / step); i * step < w.Right; i++)
        {
            uint key = At(seed, i, j);
            double x = (i + Unit(key ^ 1)) * step, y = (j + Unit(key ^ 2)) * step;
            if (x < w.Left || y < w.Bottom || x >= w.Right || y >= w.Top || water.At(x, y) <= 0) continue;
            double inside = water.Inside(x, y), chance = Unit(key ^ 3);
            Thing? kind = null;
            var here = Planting.Look(world.Seed, relief, x, y);
            foreach (var belt in Planting.InWater)
            {
                if (inside < belt.From || inside > belt.To || (chance -= belt.Rule.At(here)) >= 0) continue;
                kind = belt.Rule.Thing;
                break;
            }
            if (kind == null || world.Built.Any(t => t.Path.Within(x, y, Setback)) || world.Sites.Any(s => s.Holds(x, y)) || world.Alignment?.Within(x, y, Setback) == true) continue;
            // Reeds are the tallest.
            yield return new(x, y, (kind == Thing.Reeds ? 1.1 : 0.8) + 0.5 * Unit(key ^ 4), (int)(Mix(key ^ 5) % 360), kind.Value);
        }
    }
}
