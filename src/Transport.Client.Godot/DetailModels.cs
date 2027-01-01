using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.World;

// The meshes and the paint of the tiles in the detail lab. detail.gdshader moves the vertices between two levels.
internal sealed class DetailModels
{
    // See the shader.
    private const float Whole = 0.85f, Gone = 0.97f;
    // The corners along the border of a tile, once around.
    private static int[] Border()
    {
        const int side = DetailMesh.Side, row = DetailMesh.Row;
        return [.. Enumerable.Range(0, side), .. Enumerable.Range(0, side).Select(i => i * row + side),
            .. Enumerable.Range(0, side).Select(i => side * row + side - i), .. Enumerable.Range(0, side).Select(i => (side - i) * row)];
    }

    private static readonly int[] border = Border(), order = Order();

    // The tricks that the shader knows, with their names there.
    private static readonly (DetailTricks Trick, string Name)[] names = [(DetailTricks.Textures, "detail_textured"), (DetailTricks.Fine, "detail_refined"),
        (DetailTricks.Repeats, "detail_shifted"), (DetailTricks.Heights, "detail_stacked"), (DetailTricks.Sides, "detail_sided")];
    private static readonly Shader shader = Open();
    // For tiles without fine shading. The others have a copy, because each has a picture of its own.
    private readonly ShaderMaterial paint = new() { Shader = shader };
    public DetailDyes Dyes { get; private set; }
    // Null if the graphics card cannot work out light.
    private readonly DetailCard? card = DetailCard.Open();

    // What changes while the lab runs is shared by all materials. The shader can only be read once it exists.
    private static Shader Open()
    {
        RenderingServer.GlobalShaderParameterAdd("detail_eye", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Zero);
        RenderingServer.GlobalShaderParameterAdd("detail_scale", RenderingServer.GlobalShaderParameterType.Float, 1000f);
        foreach (string name in (string[])[.. names.Select(n => n.Name), "detail_slides", "detail_lined", "detail_tinted"])
            RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Bool, false);
        DetailDyes.Open();
        return new() { Code = FileAccess.GetFileAsString("res://shaders/detail.gdshader") };
    }

    public DetailModels()
    {
        DetailLift.Prepare();
        var palette = Palette.Textured;
        paint.SetShaderParameter("tiles", Terrain.Colors);
        paint.SetShaderParameter("tilts", Terrain.Tilts);
        paint.SetShaderParameter("tile_metres", Terrain.Metres);
        paint.SetShaderParameter("kinds", DetailLift.Kinds);
        paint.SetShaderParameter("fine_metres", DetailLift.FineSize);
        paint.SetShaderParameter("side", DetailMesh.Side);
        paint.SetShaderParameter("finer", DetailMesh.Finer);
        paint.SetShaderParameter("whole", Whole);
        paint.SetShaderParameter("gone", Gone);
        paint.SetShaderParameter("low_grass", new Color(palette.Grass[1]));
        paint.SetShaderParameter("high_grass", new Color(palette.Grass[3]));
        paint.SetShaderParameter("stone", new Color(palette.Cliff[1]));
        Dyes = DetailDyes.Of(DetailTricks.None, paint);
        paint.SetShaderParameter("line_color", new Color(palette.Deep));
    }

    public static void Paint(bool lined, bool tinted, DetailTricks tricks)
    {
        foreach (var (trick, name) in names) RenderingServer.GlobalShaderParameterSet(name, tricks.Has(trick));
        RenderingServer.GlobalShaderParameterSet("detail_lined", lined);
        RenderingServer.GlobalShaderParameterSet("detail_tinted", tinted);
    }

    // Scale is the height in pixels of something 1 m high that is 1 m away.
    public static void Look(Vector3 eye, float scale, bool slides)
    {
        RenderingServer.GlobalShaderParameterSet("detail_scale", scale);
        RenderingServer.GlobalShaderParameterSet("detail_eye", eye);
        RenderingServer.GlobalShaderParameterSet("detail_slides", slides);
    }

    // A tile without a mesh yet.
    public static MeshInstance3D Tile(int level, int x, int y)
    {
        float size = (float)DetailMesh.Size(level);
        var node = new MeshInstance3D { Position = new(x * size, 0, y * size), Visible = false };
        node.SetInstanceShaderParameter("step_size", (float)DetailLand.Spacing(level));
        node.SetInstanceShaderParameter("tint", Tint(level));
        return node;
    }

    // Reach is the distance at which the level of this tile begins, and grown how far a new tile has come from 0 to 1.
    public static void Show(MeshInstance3D node, float reach, float grown)
    {
        node.SetInstanceShaderParameter("reach", reach);
        node.SetInstanceShaderParameter("grown", grown);
    }

    // Neighbouring levels are far apart on the color wheel.
    private static Color Tint(int level) => Color.FromHsv(level * 0.38f % 1, 0.75f, 0.9f);

    // Whether the graphics card works out the light of this land. Workers do it otherwise.
    public bool OnCard(DetailRecipe recipe) => recipe.OnCard && card?.Knows(recipe) == true;

    // Whether this frame has enough work for the card.
    public bool Full => card?.Waiting >= DetailCard.Most;

    // The time of the card for one tile in milliseconds, or 0.
    public double Made => card?.Made ?? 0;

    // Tiles that are made from now on have the colors of this land.
    public void Restart(DetailRecipe recipe)
    {
        Dyes = DetailDyes.Of(recipe.Tricks, paint);
        card?.Restart();
    }

    public void Run() => card?.Run();

    // Asks the card for the light of a tile, if it works that out. Fill uses it.
    public void Light(MeshInstance3D node, DetailLand land, DetailRecipe recipe, int level, int x, int y)
    {
        card?.Free(node);
        if (OnCard(recipe)) card?.Ask(node, land, recipe, level, x, y);
    }

    public void Remove(MeshInstance3D node)
    {
        card?.Free(node);
        node.QueueFree();
    }

    public void Close() => card?.Close();

    public void Fill(MeshInstance3D node, int level, DetailMesh mesh)
    {
        const int row = DetailMesh.Row;
        float step = (float)DetailLand.Spacing(level), size = (float)DetailMesh.Size(level);
        // The outer ends of the flaps come after all corners.
        int[] all = [.. Enumerable.Range(0, row * row), .. border];
        var arrays = Sketch.Arrays();
        arrays[(int)Mesh.ArrayType.Vertex] = Array.ConvertAll(all,
            k => new Vector3(k % row * step, (float)(mesh.Corners[k].Height + mesh.Corners[k].Rise), k / row * step));
        arrays[(int)Mesh.ArrayType.Normal] = Array.ConvertAll(all,
            k => new Vector3(-(float)mesh.Corners[k].SlopeX, 1, -(float)mesh.Corners[k].SlopeY).Normalized());
        arrays[(int)Mesh.ArrayType.TexUV] = Array.ConvertAll(all, k => new Vector2((float)mesh.Corners[k].Steep, (float)mesh.Corners[k].OldSteep));
        arrays[(int)Mesh.ArrayType.TexUV2] = Array.ConvertAll(all,
            k => new Vector2((float)mesh.Corners[k].Rise, (float)mesh.Corners[k].OldRise));
        arrays[(int)Mesh.ArrayType.Custom0] = all.SelectMany((k, i) => new[]
            { (float)(mesh.Corners[k].OldHeight + mesh.Corners[k].OldRise), (float)mesh.Corners[k].OldSlopeX, (float)mesh.Corners[k].OldSlopeY,
                i < row * row ? 0 : 1 }).ToArray();
        arrays[(int)Mesh.ArrayType.Index] = order;
        node.Mesh = Sketch.Surface(new(), arrays, Shaded(card?.Of(node) ?? Picture(mesh)),
            (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        // Old heights can lie outside the box of the vertices.
        node.CustomAabb = new(new(-step, (float)mesh.Low - 2 * step, -step), new(size + 2 * step, (float)(mesh.Top - mesh.Low) + 2 * step, size + 2 * step));
    }

    private static Texture2D? Picture(DetailMesh mesh)
    {
        if (mesh.Leans == null) return null;
        var picture = Image.CreateFromData(DetailMesh.LeanRow, DetailMesh.LeanRow, false, Image.Format.Rgbah, mesh.Leans);
        picture.GenerateMipmaps();
        return ImageTexture.CreateFromImage(picture);
    }

    private ShaderMaterial Shaded(Texture2D? picture)
    {
        if (picture == null) return paint;
        var own = (ShaderMaterial)paint.Duplicate();
        own.SetShaderParameter("shaded", true);
        own.SetShaderParameter("leans", picture);
        return own;
    }

    private static int[] Order()
    {
        const int side = DetailMesh.Side, row = DetailMesh.Row;
        var all = new List<int>();
        for (int j = 0; j < side; j++)
            for (int i = 0; i < side; i++)
            {
                int p = j * row + i, q = p + 1, r = p + row, s = r + 1;
                all.AddRange([p, q, s, p, s, r]);
            }
        var around = border;
        for (int i = 0; i < around.Length; i++)
        {
            int next = (i + 1) % around.Length, foot = row * row + i, after = row * row + next;
            all.AddRange([around[i], around[next], after, around[i], after, foot]);
        }
        return [.. all];
    }
}
