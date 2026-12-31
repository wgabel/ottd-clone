using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

// The painted textures of the land, in the order of the constants in terrain.gdshaderinc. The owner made them. A file holds the
// color and in alpha how high each spot stands. The file with "-tilt" holds the way the surface leans, to the right in red and up
// in green. The folder also has textures that nothing uses yet.
internal static class Terrain
{
    // Metres is how much land one tile covers in close views. A tint pulls the color towards it by a share, and light makes the
    // whole tile brighter or darker, so that all of them lie in the same light.
    private sealed record Tile(string Name, float Metres, string? Tint = null, float Share = 0, float Light = 1);

    private static readonly Tile[] tiles =
    [
        // Steppe.
        new("steppe", 26), new("pasture", 34), new("loess", 38), new("sage", 24), new("moor", 32), new("hardpan", 36), new("salt", 34),
        // Green plains. They are painted brighter than the others.
        new("pale-grass", 38, Share: 0.12f, Light: 0.70f), new("lime-ridges", 42, Share: 0.12f, Light: 0.71f), new("sunwash", 46, Share: 0.12f, Light: 0.69f),
        new("mint-sage", 40, Share: 0.12f, Light: 0.75f), new("deep-olive", 36, Share: 0.12f, Light: 0.83f), new("rose-earth", 38, Share: 0.12f, Light: 0.74f), new("turquoise-bloom", 44, Share: 0.12f, Light: 0.72f),
        // Forests, bare earth, shores and swamps. Red earth and red leaves are toned down, because red means stop.
        new("moss", 24), new("lichen", 20, "5c4a29", 0.45f), new("silt", 26), new("mud", 30), new("clay", 30, "9e7352", 0.45f), new("marl", 30, "806145", 0.6f), new("ash", 30),
        new("sand", 44), new("gravel", 18), new("scree", 20),
        // Rock: most mountains, tables and volcanoes.
        new("slate", 46, "736b66", 0.6f, 1.05f), new("limestone", 40, "9d8266", 0.5f), new("oxide", 44, "9e6e54", 0.62f), new("basalt", 46)
    ];
    private const int Side = 512;

    public static float[] Metres { get; } = [.. tiles.Select(t => t.Metres)];

    // Reading them takes a while, so a worker does it before the first use.
    private static readonly Lazy<(Image Color, Image Tilt)[]> read = new(() =>
    {
        var all = new (Image, Image)[tiles.Length];
        Parallel.For(0, all.Length, i => all[i] = (Color(tiles[i]), Tilt(tiles[i])));
        return all;
    });
    public static void Prepare() => _ = read.Value;

    // One tile with its mipmaps. Alpha is the height of each spot.
    public static Image Painted(int tile) => read.Value[tile].Color;

    private static Texture2DArray? colors, tilts;
    public static Texture2DArray Colors => colors ??= Stack(read.Value.Select(t => t.Color));
    public static Texture2DArray Tilts => tilts ??= Stack(read.Value.Select(t => t.Tilt));

    private static Texture2DArray Stack(System.Collections.Generic.IEnumerable<Image> images)
    {
        var stack = new Texture2DArray();
        if (stack.CreateFromImages([.. images]) is var error && error != Error.Ok) throw new InvalidOperationException($"The textures of the land do not fit together: {error}.");
        return stack;
    }

    private static Image Load(string name)
    {
        var image = new Image();
        if (image.LoadWebpFromBuffer(FileAccess.GetFileAsBytes($"res://terrain/{name}.webp")) != Error.Ok) throw new InvalidOperationException($"The texture {name} is missing.");
        image.Convert(Image.Format.Rgba8);
        if (image.GetWidth() != Side || image.GetHeight() != Side) throw new InvalidOperationException($"The texture {name} must be {Side} pixels wide and high.");
        return image;
    }

    private static Image Tilt(Tile tile)
    {
        var image = Load(tile.Name + "-tilt");
        image.Convert(Image.Format.Rg8);
        image.GenerateMipmaps();
        return image;
    }

    private static Image Color(Tile tile)
    {
        var image = Load(tile.Name);
        if (tile.Share > 0 || tile.Light != 1)
        {
            byte[] data = image.GetData();
            float Tone(int i) => 0.3f * data[i] + 0.6f * data[i + 1] + 0.1f * data[i + 2];
            float mean = 0;
            for (int i = 0; i < data.Length; i += 4) mean += Tone(i) * 4 / data.Length;
            // Without a tint a color gets only paler.
            var tint = tile.Tint == null ? Vector3.One : Palette.Paint(tile.Tint) * 255 / mean;
            for (int i = 0; i < data.Length; i += 4)
            {
                float tone = Tone(i);
                for (int k = 0; k < 3; k++) data[i + k] = (byte)Math.Clamp((data[i + k] * (1 - tile.Share) + tint[k] * tone * tile.Share) * tile.Light + 0.5f, 0, 255);
            }
            image = Image.CreateFromData(Side, Side, false, Image.Format.Rgba8, data);
        }
        image.GenerateMipmaps();
        return image;
    }
}
