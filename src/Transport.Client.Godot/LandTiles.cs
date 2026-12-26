using System.Collections.Generic;
using Godot;
using System.Linq;
using Transport.Presentation;
using Transport.World;

// Hills and mountains of one tile. A worker prepares the numbers and the main thread makes meshes from them. Rock has a fine
// mesh for close views and a coarser one of the same shape for wide views.
internal sealed class LandTile
{
    // Views wider than this show the coarser mesh.
    public const float Close = 500;
    private readonly Godot.Collections.Array? near, far;
    public float Top { get; }

    // Without detail only the coarser mesh is made and shown in every view.
    public LandTile(Earthworks ground, Transport.World.Window bounds, bool detail)
    {
        var coarse = new LandMesh(ground, bounds, 4);
        Top = (float)coarse.Top;
        far = Arrays(coarse.Corners, coarse.Triangles);
        if (!detail) return;
        var fine = new LandMesh(ground, bounds);
        Top = (float)fine.Top;
        // Without rock both are the same.
        if (fine.Triangles.Count != coarse.Triangles.Count) near = Arrays(fine.Corners, fine.Triangles);
    }

    // For views from very high above.
    public LandTile(WideLand land) => (far, Top) = (Arrays(land.Corners, land.Triangles), (float)land.Top);

    private static Godot.Collections.Array? Arrays(List<LandCorner> corners, List<int> triangles)
    {
        if (triangles.Count == 0) return null;
        var mesh = Sketch.Arrays();
        mesh[(int)Mesh.ArrayType.Vertex] = corners.Select(c => new Vector3((float)c.X, (float)c.Height, (float)c.Y)).ToArray();
        mesh[(int)Mesh.ArrayType.Normal] = corners.Select(c => new Vector3((float)c.NormalX, 1, (float)c.NormalY).Normalized()).ToArray();
        // The shader reads how bare the land is, whether somebody dug here, how deep it lies, how burnt it is and where the gullies are.
        mesh[(int)Mesh.ArrayType.TexUV] = corners.Select(c => new Vector2((float)c.Bare, c.Dug ? 1 : 0)).ToArray();
        mesh[(int)Mesh.ArrayType.TexUV2] = corners.Select(c => new Vector2((float)c.Foot, (float)c.Scorch)).ToArray();
        mesh[(int)Mesh.ArrayType.Custom0] = corners.SelectMany(c => new[] { (float)c.Large.Across, (float)c.Large.Down, (float)c.Small.Across, (float)c.Small.Down }).ToArray();
        mesh[(int)Mesh.ArrayType.Index] = triangles.ToArray();
        return mesh;
    }

    // Each with the narrowest and widest view that shows it.
    public IEnumerable<(MeshInstance3D Node, float From, float To)> Nodes()
    {
        const long format = (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift;
        if (near != null) yield return (new() { Mesh = Sketch.Surface(new(), near, Ink.Ground(), format) }, 0, Close);
        if (far != null) yield return (new() { Mesh = Sketch.Surface(new(), far, Ink.Ground(), format) }, near == null ? 0 : Close, float.PositiveInfinity);
    }
}

internal static class Scenery
{
    public static BuiltTrack Of(Transport.Simulation.RailTrack track) => new(track.Path, track.StartHeightMm, track.EndHeightMm);
}
