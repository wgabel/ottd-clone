namespace Transport.World;

// Simple land for the detail lab. No game has it. It consists of layers of noise, and each level of detail adds one that is half as
// wide as the last. A level is only asked for heights that stand far enough apart to show its layers.
//
// Strength changes the layers that are finer than the 8 m between corners of the land in games.
public sealed class DetailLand(uint seed, double strength = 1)
{
    // Metres between corners at level 0. Every further level has half as many.
    public const double Widest = 512;
    public const int Levels = 15;
    // The level with a corner every 8 m, as in the land of games.
    public const int Rules = 6;
    // A layer is this many times as wide as the distance between corners, so that they can show it.
    private const double Wave = 4;
    // How far each layer rises and falls in metres, from the widest to the finest.
    private static readonly double[] heights = [150, 100, 55, 27, 12, 5, 2, 0.8, 0.45, 0.24, 0.13, 0.07, 0.035, 0.018, 0.009];
    // Layers of level 0 that are wider than its own.
    private const double Broad = 4, BroadHeight = 260;
    // Some land is rough and some is calm. Layers up to this level are the same everywhere.
    private const int Even = 0;
    private const double Regions = 3000;
    // From here on every second layer has small ledges and cracks instead of round bumps.
    private const int LedgesFrom = 7;

    public static double Spacing(int level) => Widest / (1 << level);

    // The height in metres with all layers up to a level.
    public double Height(double x, double y, int level)
    {
        double width = Wave * Widest, all = Layer(20, x, y, width * Broad) * BroadHeight, rough = level > Even ? Rough(x, y) : 1;
        for (int i = 0; i <= level; i++) all += Layer(i, x, y, width / (1 << i)) * Reach(i) * (i > Even ? rough : 1);
        return all;
    }

    // The most that a level can add to the height of the one before it, in metres.
    public double Most(int level) => Reach(level) * 2;

    private double Reach(int level) => heights[level] * (level > Rules ? strength : 1);

    private double Layer(int level, double x, double y, double width)
    {
        uint key = Noise.Mix(seed + (uint)level * 0x9E3779B9);
        // Every layer has its grid turned and moved, or all would be zero at the same places.
        double angle = level * 0.7 + 0.3, sin = Math.Sin(angle), cos = Math.Cos(angle);
        double a = Noise.Smooth(key, (x * cos - y * sin) / width + (key & 0xff) / 256.0, (x * sin + y * cos) / width + (key >> 8 & 0xff) / 256.0);
        return level is >= LedgesFrom and < Levels && (level - LedgesFrom) % 2 == 0 ? 0.4 - 1.6 * Math.Abs(a) : a;
    }

    private double Rough(double x, double y) =>
        Math.Clamp(0.9 + 2.2 * Noise.Smooth(Noise.Mix(seed ^ 0x51ED270B), x / Regions + 0.37, y / Regions + 0.61), 0.25, 1.9);
}
