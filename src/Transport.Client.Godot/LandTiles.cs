using Godot;
using System.Linq;
using Transport.Presentation;

// Hills and mountains of one tile. A worker prepares the numbers and the main thread makes meshes from them.
internal sealed class LandTile
{
    // Strokes on rock are left out in wider views than this.
    public const float InkFar = 900;
    private readonly Godot.Collections.Array? ground, ink;
    public float Top { get; }

    public LandTile(LandMesh land, int seed)
    {
        Top = (float)land.Top;
        if (land.Triangles.Count == 0) return;
        ground = Sketch.Arrays();
        ground[(int)Mesh.ArrayType.Vertex] = land.Corners.Select(c => new Vector3((float)c.X, (float)c.Height, (float)c.Y)).ToArray();
        ground[(int)Mesh.ArrayType.Normal] = land.Corners.Select(c => new Vector3((float)c.NormalX, 1, (float)c.NormalY).Normalized()).ToArray();
        // The shader reads how bare the land is, whether somebody dug here and how deep it lies.
        ground[(int)Mesh.ArrayType.TexUV] = land.Corners.Select(c => new Vector2((float)c.Bare, c.Dug ? 1 : 0)).ToArray();
        ground[(int)Mesh.ArrayType.TexUV2] = land.Corners.Select(c => new Vector2((float)c.Foot, 0)).ToArray();
        ground[(int)Mesh.ArrayType.Index] = land.Triangles.ToArray();

        var pen = new Sketch(seed);
        foreach (var (a, b, left, right, bend) in land.Folds)
        {
            Vector3 n = new((float)left.X, (float)left.Up, (float)left.Y), m = new((float)right.X, (float)right.Up, (float)right.Y);
            var lift = (n + m) * 0.2f;
            pen.Fold(At(a) + lift, At(b) + lift, 0.3f + 0.9f * Mathf.Clamp((0.95f - (float)bend) * 1.6f, 0.2f, 1), n, m);
        }
        ink = pen.Strokes();
        static Vector3 At((double X, double Y, double Height) p) => new((float)p.X, (float)p.Height, (float)p.Y);
    }

    public (MeshInstance3D? Ground, MeshInstance3D? Ink) Nodes() =>
        (ground == null ? null : new() { Mesh = Sketch.Surface(new(), ground, Ink.Ground(), 0) },
         ink == null ? null : new() { Mesh = Sketch.Drawn(ink, Ink.Folds()), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
}

internal static class Scenery
{
    public static BuiltTrack Of(Transport.Simulation.RailTrack track) => new(track.Path, track.StartHeightMm, track.EndHeightMm);
}
