using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.World;

// The rocks along the walls of ravines. CliffLand.cs says where they stand. tools/cliffs/build.py makes the parts and textures.py their
// textures, see docs/superpowers/plans/2026-12-29-stitched-cliffs.md.
internal static class Cliffs
{
    private const string Folder = "res://cliffs/";
    // In the order of CliffPart.
    private static readonly string[] files = ["wide-1", "wide-2", "wide-3", "broken-1", "narrow-1", "narrow-2", "rubble-1", "rubble-2"];
    // Limestone in the game. Pictures can try others.
    public static string Texture { get; set; } = "limestone";

    // All rocks share it, so they change their colors together with the ground.
    private static ShaderMaterial? paint;

    public static IEnumerable<ArrayMesh> Rocks() => files.Select(Load);

    public static void Wear(Palette palette, bool textured)
    {
        var paint = Paint();
        paint.SetShaderParameter("daytime", Palette.Paint(palette.Daytime));
        // The parts have the colors of gray rock. Textured land needs them lighter, because the sun stands behind the walls that face the
        // camera. Painted land gives them the rock of its map.
        var (dry, wet) = (Palette.Paint(palette.Cliff[1]), Palette.Paint(palette.Slate[1]));
        paint.SetShaderParameter("dye", textured ? new Vector3(1.75f, 1.55f, 1.3f) : dry.Lerp(wet, 0.3f) / new Vector3(0.55f, 0.48f, 0.43f));
    }

    private static ShaderMaterial Paint()
    {
        if (paint != null) return paint;
        paint = new() { Shader = GD.Load<Shader>("res://shaders/cliff.gdshader") };
        paint.SetShaderParameter("worn", Texture != "plain");
        if (Texture == "plain") return paint;
        foreach (var (slot, name) in new[] { ("rock", "soft"), ("bump", "soft-normal") })
        {
            var image = new Image();
            if (image.LoadWebpFromBuffer(FileAccess.GetFileAsBytes($"{Folder}{Texture}-{name}.webp")) != Error.Ok) throw new ArgumentException($"Cliffs have no texture {Texture}.");
            image.GenerateMipmaps();
            paint.SetShaderParameter(slot, ImageTexture.CreateFromImage(image));
        }
        return paint;
    }

    // Every corner of every triangle has 11 numbers: place, direction, color and place in the texture.
    private static ArrayMesh Load(string name)
    {
        var bytes = FileAccess.GetFileAsBytes($"{Folder}{name}.rock");
        var n = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, n, 0, n.Length * 4);
        var corners = Enumerable.Range(0, n.Length / 11).Select(k => k * 11).ToArray();
        Vector3 At(int k) => new(n[k], n[k + 1], n[k + 2]);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = corners.Select(k => At(k)).ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = corners.Select(k => At(k + 3)).ToArray();
        arrays[(int)Mesh.ArrayType.Color] = corners.Select(k => new Color(n[k + 6], n[k + 7], n[k + 8])).ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = corners.Select(k => new Vector2(n[k + 9], n[k + 10])).ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, Paint());
        return mesh;
    }

    // A deep place in the ravine closest to the middle of the map, or none.
    public static (int X, int Y)? Find(Relief relief)
    {
        var land = new CliffLand(relief, []);
        for (int ring = 0; ring < 60; ring++)
        for (int j = -ring; j <= ring; j++)
        for (int i = -ring; i <= ring; i++)
        {
            var (x, y) = (i * 100, j * 100);
            if (Math.Max(Math.Abs(i), Math.Abs(j)) == ring && relief.Fall(x, y) > 36 && land.Depth(x, y) > 40) return (x, y);
        }
        return null;
    }
}
