using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// The gradient in the file of a land, as the noise node lab shows it: from the lowest place of its map to the highest. Also where snow lies.
internal sealed class DetailDyes
{
    private const int Steps = 1024, Side = 256;
    // The width of the map in the lab.
    private const double Wide = 8192;
    // Colors as light as this count as white.
    private const float White = 0.85f;

    // Null if the file has no gradient.
    private readonly Texture2D? picture;

    // The lowest and the highest land in metres, where the gradient begins and ends.
    private readonly Vector2 ends;

    // Where the last color before white is, from 0 to 1. Snow replaces what comes after it.
    private readonly float bare = 1;

    private static readonly Dictionary<DetailSource, DetailDyes> known = [];

    // The colors of the land that is shown, which the paint uses from now on.
    public static DetailDyes Of(DetailTricks tricks, ShaderMaterial paint)
    {
        var source = DetailSource.Of(tricks);
        if (!known.TryGetValue(source, out var found)) known.Add(source, found = new(source));
        found.Prepare(paint);
        return found;
    }

    private DetailDyes(DetailSource source)
    {
        // The same places as in the lab. Snow needs these heights even if there is no gradient.
        double[] x = new double[Side * Side], y = new double[x.Length];
        for (int k = 0; k < x.Length; k++) (x[k], y[k]) = (((k % Side + 0.5) / Side - 0.5) * Wide, ((k / Side + 0.5) / Side - 0.5) * Wide);
        double[] all = source.Graph.All(x, y, 0, 0, 1);
        ends = new((float)(all.Min() * DetailSource.Top), (float)(all.Max() * DetailSource.Top));

        using var file = JsonDocument.Parse(source.Text);
        var node = file.RootElement.GetProperty("nodes").EnumerateArray().FirstOrDefault(n => n.GetProperty("type").GetString() == "tint");
        if (node.ValueKind == JsonValueKind.Undefined) return;
        var keys = node.GetProperty("p").GetProperty("keys").EnumerateArray()
            .Select(k => (At: k[0].GetSingle(), Color: new Color(k[1].GetString()!))).OrderBy(k => k.At).ToArray();
        bare = keys.Where(k => k.Color.Luminance < White).Select(k => k.At).DefaultIfEmpty(1).Max();
        // Not a Gradient of the engine, because the lab mixes the colors as they are written in the file.
        var colors = Image.CreateEmpty(Steps, 1, false, Image.Format.Rgb8);
        for (int i = 0; i < Steps; i++) colors.SetPixel(i, 0, Mixed(keys, i / (Steps - 1f)));
        picture = ImageTexture.CreateFromImage(colors);
    }

    // The shader can only be read once these exist.
    public static void Open()
    {
        RenderingServer.GlobalShaderParameterAdd("detail_dyed", RenderingServer.GlobalShaderParameterType.Bool, false);
        RenderingServer.GlobalShaderParameterAdd("detail_dye_ends", RenderingServer.GlobalShaderParameterType.Vec2, Vector2.Down);
        RenderingServer.GlobalShaderParameterAdd("detail_snowy", RenderingServer.GlobalShaderParameterType.Bool, false);
        foreach (string name in (string[])["detail_hollows", "detail_dark"])
            RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Bool, false);
        RenderingServer.GlobalShaderParameterAdd("detail_snow", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.One);
    }

    private void Prepare(ShaderMaterial paint)
    {
        if (picture != null) paint.SetShaderParameter("dyes", picture);
        paint.SetShaderParameter("dye_bare", bare);
        paint.SetShaderParameter("snow_color", new Color(Palette.Textured.Snow));
        paint.SetShaderParameter("bare_rock", new Color(Palette.Textured.Bare));
        paint.SetShaderParameter("dye_light", DetailLight.Level);
    }

    public void Show(DetailChoice choice)
    {
        var tricks = choice.Tricks;
        RenderingServer.GlobalShaderParameterSet("detail_dyed", picture != null && tricks.Has(DetailTricks.Dyed | DetailTricks.Drawn));
        RenderingServer.GlobalShaderParameterSet("detail_dye_ends", ends * (float)choice.High);
        RenderingServer.GlobalShaderParameterSet("detail_snowy", tricks.Has(DetailTricks.Snow));
        RenderingServer.GlobalShaderParameterSet("detail_hollows", tricks.Has(DetailTricks.Hollows));
        RenderingServer.GlobalShaderParameterSet("detail_dark", tricks.Has(DetailTricks.Dark));
        RenderingServer.GlobalShaderParameterSet("detail_snow", new Vector3((float)choice.SnowLine,
            (float)Mathf.DegToRad(choice.SnowSteep - choice.SnowSoft), (float)Mathf.DegToRad(choice.SnowSteep)));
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
