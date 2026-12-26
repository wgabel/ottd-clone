namespace Transport.World;

// How much of the plain rises into gentle hills. Chosen once for the whole world.
public enum HillAmount { None, Few, Medium, Many }

// Gentle hills on the plain, up to 25 m high. The main map tells where the land is rolling and the sublayer where single hills
// stand. The floor of every valley has the height of the plain, which is where lakes and places are. It is a formula of the
// seed and the place, and uses only arithmetic that gives the same result on every machine.
internal sealed class HillShapes(uint seed, HillAmount amount, Water water, bool mountains)
{
    public const double Highest = 25;
    // Share of the plain without rolling land, and the share of rolling land that is the floor of a valley.
    private readonly (double Calm, double Floor) level = amount switch { HillAmount.Few => (0.4, 0.06), HillAmount.Medium => (-0.2, 0), _ => (-0.3, -0.15) };

    public double Height(double x, double y)
    {
        double free = Free(x, y);
        if (free == 0) return 0;
        double strength = Ease((WorldMaps.RollingLand.At(seed, x, y) - level.Calm) / 0.3);
        if (strength == 0) return 0;
        double rise = (WorldMaps.Rises.At(seed, x, y) - level.Floor) / (1 - level.Floor);
        return rise <= 0 ? 0 : Highest * free * strength * Gentle(rise);
    }

    // How much of a hill is left, from 0 to 1. Hills run out at the foot of mountains, which begin where their map passes 0.6, and
    // before the shore of a lake.
    private double Free(double x, double y)
    {
        double free = mountains ? Fade(Math.Clamp((0.74 - WorldMaps.Mountains.At(seed, x, y)) / 0.15, 0, 1)) : 1;
        return free == 0 || water.IsDry ? free : free * Fade(Math.Clamp((-0.03 - water.Level(x, y)) / 0.35, 0, 1));
    }

    private static double Ease(double v)
    {
        double t = Math.Min(1, Math.Max(0, v));
        return t * t * (3 - 2 * t);
    }

    // Starts level at the floor of a valley and then rises evenly.
    private static double Gentle(double t) => t < 0.2 ? t * t / 0.36 : (0.4 * t - 0.04) / 0.36;

    // Even in between and level at both ends, so that no crease shows where hills begin to run out.
    private static double Fade(double t) => t < 0.2 ? t * t / 0.32 : t > 0.8 ? 1 - (1 - t) * (1 - t) / 0.32 : (t - 0.1) / 0.8;
}
