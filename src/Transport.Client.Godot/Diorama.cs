using Godot;
using System.Collections.Generic;
using Transport.Presentation;
using Transport.World;

// Meshes are disposable. No Godot objects or material data enter the world model.
internal sealed class Diorama
{
    private readonly List<(Transform3D Pose, Color Tint)> boxes = new(), pines = new();

    public static int Build(Node3D root, ScenerySnapshot snapshot, Transport.World.Window bounds)
    {
        var model = new Diorama();
        model.Box((bounds.Left + bounds.Right) / 2f, -2, (bounds.Bottom + bounds.Top) / 2f, bounds.Right - bounds.Left, 4, bounds.Top - bounds.Bottom, "93bd57");
        int count = 0;
        var dark = new Color("126453");
        var light = new Color("61aa55");
        foreach (var tree in ForestGenerator.Sample(snapshot, bounds))
        {
            count++;
            float h = tree.Height * 0.7f;
            var tint = dark.Lerp(light, tree.Tint / 255f);
            model.Box(tree.X, h * 0.18f, tree.Y, 0.65f, h * 0.36f, 0.65f, "754432");
            for (int layer = 0; layer < 3; layer++)
            {
                float radius = h * (0.25f - layer * 0.043f);
                var basis = Basis.FromScale(new Vector3(radius, h * 0.46f, radius))
                    .Rotated(Vector3.Up, Mathf.DegToRad(tree.Rotation));
                model.pines.Add((new Transform3D(basis, new Vector3(tree.X, h * (0.41f + layer * 0.18f), tree.Y)),
                    tint.Lightened(layer * 0.055f)));
            }
        }
        foreach (var path in snapshot.Built) model.Track(path, bounds);
        Flush(root, new BoxMesh(), model.boxes);
        Flush(root, new CylinderMesh { TopRadius = 0, BottomRadius = 1, Height = 1, RadialSegments = 8 }, model.pines);
        return count;
    }

    private Transform3D frame = Transform3D.Identity;

    private static Transform3D Frame(RailPose p) =>
        new(new Basis(Vector3.Up, -(float)p.Angle), new Vector3((float)p.X, 0, (float)p.Y));

    private void Box(float x, float y, float z, float w, float h, float d, string color) =>
        boxes.Add((frame * new Transform3D(Basis.FromScale(new Vector3(w, h, d)), new Vector3(x, y, z)), new Color(color)));

    // Metre intervals inside the window are disposable client geometry.
    private void Track(RailPath path, Transport.World.Window bounds)
    {
        foreach (long mm in Preview.Samples(path, 1000, (bounds.Left + bounds.Right) / 2d,
                     (bounds.Top + bounds.Bottom) / 2d, System.Math.Max(bounds.Right - bounds.Left, bounds.Top - bounds.Bottom) / 2d + 4))
        {
            if (mm == path.LengthMm) break;
            long end = System.Math.Min(mm + 1000, path.LengthMm);
            frame = Frame(path.PointAt((mm + end) / 2));
            float length = (end - mm) / 1000f;
            Box(0, 0.08f, 0, length + 0.05f, 0.2f, 5, "998f7d");
            Box(0, 0.26f, 0, 0.45f, 0.18f, 3.8f, "604633");
            foreach (int side in new[] { -1, 1 })
                Box(0, 0.44f, side, length + 0.025f, 0.2f, 0.2f, "aab4ba");
        }
    }

    private static void Flush(Node3D root, PrimitiveMesh mesh, List<(Transform3D Pose, Color Tint)> items)
    {
        if (items.Count == 0) return;
        mesh.Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.8f };
        var instances = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true,
            Mesh = mesh, InstanceCount = items.Count
        };
        for (int i = 0; i < items.Count; i++)
        {
            instances.SetInstanceTransform(i, items[i].Pose);
            instances.SetInstanceColor(i, items[i].Tint.SrgbToLinear());
        }
        root.AddChild(new MultiMeshInstance3D { Multimesh = instances });
    }
}
