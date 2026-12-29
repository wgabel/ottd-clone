using Transport.World;
namespace Transport.Presentation;
// A trial, see docs/superpowers/plans/2026-12-29-stitched-cliffs.md. The walls of ravines as one steep drop for rocks to stand in front
// of, only for the picture. Share is how far down the wall a place lies, from 0 at the edge to 1 on the floor.
// Only one thread may use an instance.
public sealed class CliffLand(Relief land)
{
    // Set once before the first world, by the option --cliffs.
    public static bool On { get; set; }
    private readonly Dictionary<(int, int), double> lows = [], depths = [];
    private double Low(int i, int j)
    {
        if (lows.TryGetValue((i, j), out double v)) return v;
        for (int b = -4; b <= 4; b++) for (int a = -4; a <= 4; a++) if (a * a + b * b <= 17) v = Math.Min(v, land.Corner((i + a) * 2, (j + b) * 2).Height);
        return lows[(i, j)] = v;
    }
    private double Mean(int i, int j)
    {
        if (depths.TryGetValue((i, j), out double v)) return v;
        for (int b = -2; b <= 2; b++) for (int a = -2; a <= 2; a++) v -= Low(i + a, j + b) / 25;
        return depths[(i, j)] = v;
    }
    // How deep the ravine is around a place, the same for the whole wall.
    public double Depth(double x, double y)
    {
        double u = x / 16, v = y / 16; int i = (int)Math.Floor(u), j = (int)Math.Floor(v); (u, v) = (u - i, v - j);
        return (Mean(i, j) * (1 - u) + Mean(i + 1, j) * u) * (1 - v) + (Mean(i, j + 1) * (1 - u) + Mean(i + 1, j + 1) * u) * v;
    }
    public double Share(double x, double y)
    {
        double h = land.At(x, y).Height * 2, all = 2;
        for (int k = 0; k < 8; k++) { double r = k % 2 == 0 ? 9 : 6.4; h += land.At(x + r * Math.Round(Math.Cos(k * Math.PI / 4), 3), y + r * Math.Round(Math.Sin(k * Math.PI / 4), 3)).Height; all++; }
        return -h / all / Math.Max(1, Depth(x, y));
    }
    // The drop lies around Edge and ends at Foot. A slope of rubble leads from there to the floor.
    public const double Edge = 0.07, Half = 0.045, Foot = 0.84;
    private static readonly (double F, double G)[] profile = [(0, 0), (Edge - Half, 0), (Edge + Half, Foot), (0.75, 0.97), (1, 1)];
    public double Height(double x, double y, double usual)
    {
        double deep = Depth(x, y), t = Math.Clamp((deep - 16) / 12, 0, 1);
        if (t == 0) return usual;
        double f = Share(x, y);
        if (f <= 0) return usual;
        double g = 1;
        for (int k = 1; k < profile.Length; k++) if (f <= profile[k].F) { g = profile[k - 1].G + (profile[k].G - profile[k - 1].G) * (f - profile[k - 1].F) / (profile[k].F - profile[k - 1].F); break; }
        return usual + (-g * deep - usual) * t * t * (3 - 2 * t);
    }
}
