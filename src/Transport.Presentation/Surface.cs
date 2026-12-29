using Transport.World;

namespace Transport.Presentation;

public enum Ground : byte { Grass, Earth, Concrete }

// What a square piece of ground is made of. It holds the answers of the rules on a coarse grid. Clients paint the ground
// from the same numbers, so that things stand on what the picture shows.
public sealed class Surface
{
    // Metres between the samples that decide where things stand. Views from high above can use a coarser grid.
    public const int Step = 8;
    private readonly long left, bottom;
    public double Left { get; }
    public double Bottom { get; }
    public double Pitch { get; }
    public int Side { get; }
    // Four bytes for each sample: how much grows, forest, the chance of a splat and whether it is concrete.
    public byte[] Soil { get; }
    // Two bytes: how thick flowers grow and the choice of their color.
    public byte[] Flowers { get; }
    // Four bytes: which country the open land belongs to, how wet it is, and the way downhill in both directions with one half for none.
    // Only the picture reads the country and the way.
    public byte[] Country { get; }
    // Two numbers: how far the place is above or below the shore, see Water.cs, and how swampy it is.
    public float[] Wet { get; }
    // Two numbers: how dry and sandy it is without the help of a shore, see Planting.Dryness, and the chance of a small crater.
    public float[] Dryness { get; }
    // Splats have a fixed picture, so every world starts at another place in it.
    public (int X, int Y) Shift { get; }

    public static (int X, int Y) ShiftOf(uint seed) => ((int)(seed * 2654435761u >> 20), (int)((seed ^ 0x5bd1e995u) * 2246822519u >> 20));

    // The corner is counted in samples from the origin of the world, so all pieces share one grid.
    public Surface(uint seed, Relief land, long left, long bottom, int side, double pitch = Step)
    {
        (this.left, this.bottom) = (left, bottom);
        (Left, Bottom, Side, Pitch, Shift) = (left * pitch, bottom * pitch, side, pitch, ShiftOf(seed));
        Soil = new byte[side * side * 4];
        Flowers = new byte[side * side * 2];
        Country = new byte[side * side * 4];
        Wet = new float[side * side * 2];
        Dryness = new float[side * side * 2];
        // Samples do not depend on each other. Wide sheets ask for land from far apart, so several threads share the work.
        if (pitch > Step) Parallel.For(0, side, Fill); else for (int j = 0; j < side; j++) Fill(j);

        void Fill(int j)
        {
            for (int i = 0; i < side; i++)
            {
                double x = Left + (i + 0.5) * pitch, y = Bottom + (j + 0.5) * pitch;
                var here = Planting.Look(seed, land, x, y);
                double dryness = Planting.Dryness(land, here);
                var (kind, share) = Planting.At(land, here, dryness);
                double forest = Planting.Forest(here, kind, share), concrete = Planting.Concrete.At(here);
                int at = j * side + i;
                // Overgrown craters and ravines are as green as a meadow.
                Soil[at * 4] = Byte(kind == Planting.Hollow || kind == Planting.Gorge ? here.Much + (Math.Max(here.Much, 0.82) - here.Much) * share : here.Much);
                Soil[at * 4 + 1] = Byte(forest);
                Soil[at * 4 + 2] = Byte(Planting.Patches.Sum(r => r.At(here)) * (1 - 0.6 * forest) *
                    // Old concrete shows through sand. Bare earth does not.
                    (kind == Planting.Dent || kind == Planting.Dunes && concrete > 0.5 ? 1 : 1 - share));
                Soil[at * 4 + 3] = Byte(concrete);
                Flowers[at * 2] = Byte(Planting.Flowers.At(here) * (1 - 0.8 * forest) * (kind == Planting.Dent || kind == Planting.Hollow ? 1 : 1 - share));
                Flowers[at * 2 + 1] = Byte(WorldMaps.FlowerColor.At(seed, x, y));
                var down = land.Growth.Down(x, y);
                Country[at * 4] = Byte(WorldMaps.Country.At(seed, x, y));
                Country[at * 4 + 1] = Byte(here.Wet);
                Country[at * 4 + 2] = Byte(0.5 + 0.5 * down.X);
                Country[at * 4 + 3] = Byte(0.5 + 0.5 * down.Y);
                // The finest samples are those of the rules.
                Wet[at * 2] = (float)(pitch == Water.Cell ? land.Water.Sample(left + i, bottom + j) : land.Water.Alone(x, y));
                Wet[at * 2 + 1] = kind == Planting.Marsh ? (float)share : 0;
                (Dryness[at * 2], Dryness[at * 2 + 1]) = (kind == Planting.Hollow || kind == Planting.Gorge ? -3 : (float)dryness, (float)land.DentChance(x, y));
            }
        }
        static byte Byte(double v) => (byte)Math.Clamp(v * 255 + 0.5, 0, 255);
    }

    // Covers a window and the middles of all splats that reach into it.
    public static Surface Around(uint seed, Relief land, Window w)
    {
        long left = (long)Math.Floor((w.Left - Splats.Reach) / Step) - 1, bottom = (long)Math.Floor((w.Bottom - Splats.Reach) / Step) - 1;
        double size = Math.Max((double)w.Right - w.Left, (double)w.Top - w.Bottom) + 2 * Splats.Reach;
        return new(seed, land, left, bottom, (int)Math.Ceiling(size / Step) + 4);
    }

    // Blends the four nearest samples, as a graphics card does.
    private double Blend(byte[] from, int channel, double x, double y)
    {
        int stride = from.Length / (Side * Side);
        // Counted from the origin of the world, so that rounding does not depend on the corner.
        double u = x / Pitch - 0.5, v = y / Pitch - 0.5, west = Math.Floor(u), south = Math.Floor(v);
        (u, v) = (u - west, v - south);
        int i = Math.Clamp((int)((long)west - left), 0, Side - 2), j = Math.Clamp((int)((long)south - bottom), 0, Side - 2);
        double At(int a, int b) => from[((j + b) * Side + i + a) * stride + channel] / 255.0;
        return (At(0, 0) * (1 - u) + At(1, 0) * u) * (1 - v) + (At(0, 1) * (1 - u) + At(1, 1) * u) * v;
    }

    // Depth is how many metres away the edge of the splat is. It is negative on the grass around it.
    public (Ground Kind, double Depth) At(double x, double y)
    {
        var splat = Splats.At(x + Shift.X, y + Shift.Y);
        if (splat.Own == 0) return (Ground.Grass, -Splats.Rim);
        double mx = x + splat.X, my = y + splat.Y;
        if (splat.Own > Blend(Soil, 2, mx, my)) return (Ground.Grass, -Splats.Rim);
        if (splat.Depth <= 0) return (Ground.Grass, splat.Depth);
        return (Blend(Soil, 3, mx, my) > 0.5 ? Ground.Concrete : Ground.Earth, splat.Depth);
    }

    public double Bloom(double x, double y) => Blend(Flowers, 0, x, y);
    // One of three colors for a whole drift.
    public int Color(double x, double y) => Blend(Flowers, 1, x, y) switch { < 0.42 => 0, < 0.65 => 1, _ => 2 };
}

// Shapes of splats of bare ground on a repeating square. They never touch. The rules decide which of them are there and
// what they are made of, so repeats do not show.
public static class Splats
{
    // Metres that the square covers, the farthest middle of a splat, and how far from its edge it can tell the distance on
    // the outside and altogether.
    public const float Span = 192, Reach = 24, Rim = 3, Deep = 8;
    public const int Size = 1024;
    private static readonly Lazy<byte[]> data = new(Bake);
    // Red and green lead to the middle of a splat, blue is the distance from its edge and alpha its own random number.
    public static byte[] Data => data.Value;

    // Own lies between two byte values, like all limits that samples are compared with. Equal numbers would leave the answer
    // to rounding, and then tiles or the picture could disagree.
    public static (double X, double Y, double Depth, double Own) At(double x, double y)
    {
        const double scale = Size / Span;
        int u = (int)((long)Math.Floor(x * scale) & Size - 1), v = (int)((long)Math.Floor(y * scale) & Size - 1), i = (v * Size + u) * 4;
        var d = Data;
        return ((d[i] / 255.0 - 0.5) * 2 * Reach, (d[i + 1] / 255.0 - 0.5) * 2 * Reach, d[i + 2] / 255.0 * Deep - Rim, d[i + 2] == 0 ? 0 : (d[i + 3] - 0.5) / 255);
    }

    private static byte[] Bake()
    {
        const float scale = Size / Span;
        var random = new Random(11);
        float Next(float a, float b) => a + random.NextSingle() * (b - a);
        static float Around(float d) => d - MathF.Round(d / Span) * Span;
        // Smooth noise that repeats with the square makes the edges uneven.
        const int waves = 64;
        var rough = new float[waves * waves];
        for (int i = 0; i < rough.Length; i++) rough[i] = Next(-2, 2);
        float Rough(float x, float y)
        {
            (x, y) = (x * waves / Span, y * waves / Span);
            int i = (int)MathF.Floor(x), j = (int)MathF.Floor(y);
            float u = x - i, v = y - j;
            (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
            float At(int a, int b) => rough[(j + b & waves - 1) * waves + (i + a & waves - 1)];
            return (At(0, 0) * (1 - u) + At(1, 0) * u) * (1 - v) + (At(0, 1) * (1 - u) + At(1, 1) * u) * v;
        }
        var bytes = new byte[Size * Size * 4];
        for (int i = 0; i < bytes.Length; i += 4) bytes[i] = bytes[i + 1] = 128;
        var placed = new List<(float X, float Y, float R)>();
        for (int n = 0; n < 6000; n++)
        {
            float r = Next(4, n < 900 ? 19 : 8), x = Next(0, Span), y = Next(0, Span), flat = Next(0.5f, 0.85f);
            if (placed.Exists(p => MathF.Pow(Around(p.X - x), 2) + MathF.Pow(Around(p.Y - y), 2) < MathF.Pow(p.R + r + 2 * Rim - 1, 2))) continue;
            placed.Add((x, y, r));
            var (sin, cos) = MathF.SinCos(Next(-0.7f, 0.5f));
            var (p2, p3, p5) = (Next(0, 6.3f), Next(0, 6.3f), Next(0, 6.3f));
            byte own = (byte)random.Next(1, 256);
            for (int v = (int)((y - r - Rim) * scale); v <= (y + r + Rim) * scale; v++)
                for (int u = (int)((x - r - Rim) * scale); u <= (x + r + Rim) * scale; u++)
                {
                    float dx = (u + 0.5f) / scale - x, dy = (v + 0.5f) / scale - y;
                    float a = dx * cos + dy * sin, b = (dy * cos - dx * sin) / flat, turn = MathF.Atan2(b, a);
                    float edge = r * (0.74f + 0.12f * MathF.Sin(2 * turn + p2) + 0.09f * MathF.Sin(3 * turn + p3) + 0.05f * MathF.Sin(5 * turn + p5));
                    float depth = (edge - MathF.Sqrt(a * a + b * b)) * flat;
                    if (depth <= -Rim) continue;
                    depth += Rough(x + dx, y + dy);
                    int at = ((v & Size - 1) * Size + (u & Size - 1)) * 4;
                    bytes[at] = (byte)Math.Clamp((0.5f - dx / Reach / 2) * 255 + 0.5f, 0, 255);
                    bytes[at + 1] = (byte)Math.Clamp((0.5f - dy / Reach / 2) * 255 + 0.5f, 0, 255);
                    bytes[at + 2] = (byte)Math.Clamp((depth + Rim) / Deep * 255, 0, 255);
                    bytes[at + 3] = own;
                }
        }
        return bytes;
    }
}
