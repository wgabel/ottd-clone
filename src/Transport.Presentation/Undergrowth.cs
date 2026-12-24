using Transport.World;

namespace Transport.Presentation;

public enum PlantKind : byte { Grass, Fern, Stone }
public readonly record struct Plant(double X, double Y, double Size, int Rotation, PlantKind Kind);

// Decorative grass, ferns and stones. Every candidate depends only on the seed and its own cell, so any window gives the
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

    // Smooth value noise. Grass grows in patches with bare ground between them.
    static double Patch(uint seed, double x, double y)
    {
        long i = (long)Math.Floor(x), j = (long)Math.Floor(y);
        double u = x - i, v = y - j;
        (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
        double Corner(int a, int b) => Unit(At(seed, i + a, j + b));
        return (Corner(0, 0) * (1 - u) + Corner(1, 0) * u) * (1 - v) + (Corner(0, 1) * (1 - u) + Corner(1, 1) * u) * v;
    }

    public static IEnumerable<Plant> Sample(ScenerySnapshot world, Window w)
    {
        uint seed = world.Seed ^ 0x51d7a3b9u;
        for (long j = (long)Math.Floor((double)w.Bottom / Step); j * Step < w.Top; j++)
        for (long i = (long)Math.Floor((double)w.Left / Step); i * Step < w.Right; i++)
        {
            uint key = At(seed, i, j);
            double x = (i + Unit(key ^ 1)) * Step, y = (j + Unit(key ^ 2)) * Step;
            if (x < w.Left || y < w.Bottom || x >= w.Right || y >= w.Top) continue;
            double lush = Patch(seed ^ 7, x / 38, y / 22) * 0.65 + Patch(seed ^ 9, x / 13, y / 9) * 0.35;
            double chance = Unit(key ^ 3);
            PlantKind kind;
            if (chance < 0.008) kind = PlantKind.Stone;
            else if (lush > 0.56 && chance < 0.07) kind = PlantKind.Fern;
            else if (lush > 0.45 + chance * 0.2 || chance > 0.97) kind = PlantKind.Grass;
            else continue;
            if (world.Built.Any(p => p.Within(x, y, Setback)) || world.Alignment?.Within(x, y, Setback) == true) continue;
            yield return new(x, y, 0.7 + 0.8 * Unit(key ^ 4), (int)(Mix(key ^ 5) % 360), kind);
        }
    }
}
