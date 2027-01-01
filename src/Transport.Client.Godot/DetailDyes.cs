using Godot;
using System;
using System.Linq;
using System.Text.Json;

// The gradient in the file of the ridges, as the noise node lab shows it: from the lowest place of its map to the highest.
internal sealed class DetailDyes
{
    private const int Steps = 1024, Side = 256;
    // The width of the map in the lab.
    private const double Wide = 8192;

    // Null if the file has no gradient.
    private readonly Texture2D? picture;

    // The heights in metres where the gradient begins and ends.
    private readonly Vector2 ends;

    public DetailDyes()
    {
        using var file = JsonDocument.Parse(DetailRecipe.RidgesText);
        var node = file.RootElement.GetProperty("nodes").EnumerateArray().FirstOrDefault(n => n.GetProperty("type").GetString() == "tint");
        if (node.ValueKind == JsonValueKind.Undefined) return;
        var keys = node.GetProperty("p").GetProperty("keys").EnumerateArray()
            .Select(k => (At: k[0].GetSingle(), Color: new Color(k[1].GetString()!))).OrderBy(k => k.At).ToArray();
        // Not a Gradient of the engine, because the lab mixes the colors as they are written in the file.
        var colors = Image.CreateEmpty(Steps, 1, false, Image.Format.Rgb8);
        for (int i = 0; i < Steps; i++) colors.SetPixel(i, 0, Mixed(keys, i / (Steps - 1f)));
        picture = ImageTexture.CreateFromImage(colors);

        // The same places as in the lab.
        double[] x = new double[Side * Side], y = new double[x.Length];
        for (int k = 0; k < x.Length; k++) (x[k], y[k]) = (((k % Side + 0.5) / Side - 0.5) * Wide, ((k / Side + 0.5) / Side - 0.5) * Wide);
        double[] all = DetailRecipe.Ridges.All(x, y, 0, 0, 1);
        ends = new((float)(all.Min() * DetailRecipe.Top), (float)(all.Max() * DetailRecipe.Top));
    }

    // The shader can only be read once these exist.
    public static void Open()
    {
        RenderingServer.GlobalShaderParameterAdd("detail_dyed", RenderingServer.GlobalShaderParameterType.Bool, false);
        RenderingServer.GlobalShaderParameterAdd("detail_dye_ends", RenderingServer.GlobalShaderParameterType.Vec2, Vector2.Down);
    }

    public void Prepare(ShaderMaterial paint)
    {
        if (picture != null) paint.SetShaderParameter("dyes", picture);
        paint.SetShaderParameter("dye_light", DetailLight.Level);
    }

    // High is how many times as high as usual the land is.
    public void Show(DetailTricks tricks, double high)
    {
        RenderingServer.GlobalShaderParameterSet("detail_dyed", picture != null && tricks.Has(DetailTricks.Dyed | DetailTricks.Drawn));
        RenderingServer.GlobalShaderParameterSet("detail_dye_ends", ends * (float)high);
    }

    private static Color Mixed((float At, Color Color)[] keys, float at)
    {
        int next = Array.FindIndex(keys, k => k.At > at);
        if (next < 0) return keys[^1].Color;
        if (next == 0) return keys[0].Color;
        var (a, b) = (keys[next - 1], keys[next]);
        return a.Color.Lerp(b.Color, (at - a.At) / (b.At - a.At));
    }
}
