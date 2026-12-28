using Godot;
using System;

// A repeating picture of brush strokes in oil that all lie along x. Red is the tone each stroke took from the palette and green how
// thick the paint lies along the hairs of the brush. oil.gdshaderinc turns them and gives them color.
internal static class OilStrokes
{
    private const int Size = 1024;
    public static readonly Lazy<byte[]> Data = new(Bake);
    private static ImageTexture? texture;

    public static ImageTexture Texture()
    {
        if (texture != null) return texture;
        var image = Image.CreateFromData(Size, Size, false, Image.Format.Rg8, Data.Value);
        image.GenerateMipmaps();
        return texture = ImageTexture.CreateFromImage(image);
    }

    private static byte[] Bake()
    {
        var random = new Random(11);
        float Next(float a, float b) => a + random.NextSingle() * (b - a);
        var (tone, thick) = (new float[Size * Size], new float[Size * Size]);
        Array.Fill(tone, 0.5f);
        Array.Fill(thick, 0.5f);
        var (load, dry) = (new float[64], new float[64]);
        // Broad strokes first and thin ones on top.
        foreach (var (count, length, width) in new[] { (700, 210f, 50f), (1300, 130f, 26f), (1000, 75f, 11f) })
            for (int n = 0; n < count; n++)
            {
                float x = Next(0, Size), y = Next(0, Size), half = length * Next(0.5f, 1.1f) / 2, wide = width * Next(0.5f, 1.2f) / 2;
                float slant = Next(-0.24f, 0.24f), bow = Next(-0.10f, 0.10f) * half, own = Next(0.08f, 0.92f), drift = Next(-0.12f, 0.12f);
                // Each hair carries its own paint and runs dry at its own place.
                for (int i = 0; i < load.Length; i++) (load[i], dry[i]) = (Next(-1, 1), Next(0.6f, 1));
                for (int u = (int)(x - half); u <= x + half; u++)
                {
                    float a = (u - x) / half, middle = y + slant * (u - x) + bow * (1 - a * a), round = wide * MathF.Sqrt(MathF.Max(0, 1 - MathF.Pow(MathF.Abs(a), 6)));
                    for (int v = (int)MathF.Ceiling(middle - round); v <= middle + round; v++)
                    {
                        float b = (v - middle) / wide, hair = (b + 1) * 0.5f * Math.Min(wide * 1.1f, load.Length - 2);
                        int i = Math.Clamp((int)hair, 0, load.Length - 2);
                        float part = hair - i, paint = Mathf.Lerp(load[i], load[i + 1], part), end = Mathf.Lerp(dry[i], dry[i + 1], part);
                        float cover = 0.92f * Mathf.SmoothStep(-1, -0.92f, a) * (1 - Mathf.SmoothStep(end - 0.22f, end, a)) * (1 - Mathf.SmoothStep(0.85f, 1, MathF.Abs(b)));
                        int at = (v % Size + Size) % Size * Size + (u % Size + Size) % Size;
                        tone[at] = Mathf.Lerp(tone[at], own + drift * a + paint * 0.05f, cover);
                        thick[at] = Mathf.Lerp(thick[at], 0.5f + paint * 0.4f, cover);
                    }
                }
            }
        var data = new byte[Size * Size * 2];
        for (int i = 0; i < tone.Length; i++)
        {
            data[i * 2] = (byte)(Math.Clamp(tone[i], 0, 1) * 255);
            data[i * 2 + 1] = (byte)(Math.Clamp(thick[i], 0, 1) * 255);
        }
        return data;
    }
}
