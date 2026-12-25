using Godot;
using System;
using System.Collections.Generic;

// What the ground is made of. The ground shader paints it and scenery asks the same question before it puts something
// there. Both use the formulas of land.gdshaderinc, so keep the two files alike.
internal static class Land
{
    // Metres that the repeating picture of splats covers, the farthest middle of a splat, and how far from its edge it can
    // tell the distance on the outside and altogether.
    public const float Span = 192, Reach = 24, Rim = 3, Deep = 8;
    private const int Size = 1024;
    // Red and green lead to the middle of a splat, blue is the distance from its edge and alpha its own random number.
    private static readonly Lazy<byte[]> data = new(Bake);
    private static ImageTexture? picture;

    public static ImageTexture Picture()
    {
        if (picture != null) return picture;
        var image = Image.CreateFromData(Size, Size, false, Image.Format.Rgba8, data.Value);
        image.GenerateMipmaps();
        return picture = ImageTexture.CreateFromImage(image);
    }

    public enum Kind { Grass, Earth, Concrete }

    // Depth is how many metres away the edge of the splat is. It is negative on the grass around it.
    public static (Kind Kind, float Depth) At(float x, float z)
    {
        const float scale = Size / Span;
        int u = (int)MathF.Floor(x * scale), v = (int)MathF.Floor(z * scale), i = ((v & Size - 1) * Size + (u & Size - 1)) * 4;
        var d = data.Value;
        float mx = x + (d[i] / 255f - 0.5f) * 2 * Reach, mz = z + (d[i + 1] / 255f - 0.5f) * 2 * Reach, depth = d[i + 2] / 255f * Deep - Rim;
        if (d[i + 2] == 0 || d[i + 3] / 255f > Noise(mx * 0.011f + 3, mz * 0.011f + 3) * 1.5f - 0.2f) return (Kind.Grass, -Rim);
        depth += (Noise(x * 0.31f + 9, z * 0.42f + 9) - 0.5f) * 4;
        if (depth <= 0) return (Kind.Grass, depth);
        return (Noise(mx * 0.013f + 71, mz * 0.013f + 71) > 0.58f ? Kind.Concrete : Kind.Earth, depth);
    }

    // Flowers grow where this is high.
    public static float Drift(float x, float z) => Noise(x * 0.045f + 80, z * 0.06f + 80);
    // One of three colors for a whole drift.
    public static int Bloom(float x, float z) => Noise(x * 0.021f + 140, z * 0.021f + 140) switch { < 0.42f => 0, < 0.58f => 1, _ => 2 };

    private static float Fract(float v) => v - MathF.Floor(v);
    private static float Hash(float x, float y)
    {
        (x, y) = (Fract(x * 0.1031f), Fract(y * 0.1030f));
        float d = x * (y + 33.33f) + y * (x + 33.33f);
        (x, y) = (x + d, y + d);
        return Fract((x + y) * x * 7.13f);
    }

    private static float Noise(float x, float y)
    {
        float i = MathF.Floor(x), j = MathF.Floor(y), u = x - i, v = y - j;
        (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
        return Mathf.Lerp(Mathf.Lerp(Hash(i, j), Hash(i + 1, j), u), Mathf.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), u), v);
    }

    // Splats never touch. Whether one is there, and of what, depends on where on the map it lies, so repeats do not show.
    private static byte[] Bake()
    {
        const float scale = Size / Span;
        var random = new Random(11);
        float Next(float a, float b) => a + random.NextSingle() * (b - a);
        static float Around(float d) => d - MathF.Round(d / Span) * Span;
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
