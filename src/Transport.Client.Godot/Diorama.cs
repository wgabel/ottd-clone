using Godot;
using System.Collections.Generic;
using Transport.Presentation;
using Transport.World;

// Meshes are disposable. No Godot objects or material data enter the world model.
internal sealed class Diorama
{
    private readonly List<(Transform3D Pose, Color Tint)> boxes = new(), pines = new(), logs = new();

    public static int Build(Node3D root, ScenerySnapshot snapshot)
    {
        var model = new Diorama();
        var bounds = Preview.Bounds;
        model.Box(0, -2, 0, bounds.Right - bounds.Left, 4, bounds.Top - bounds.Bottom, "93bd57");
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
        foreach (var track in snapshot.Tracks) model.StraightPreview(track);
        Flush(root, new BoxMesh(), model.boxes);
        Flush(root, new CylinderMesh { TopRadius = 0, BottomRadius = 1, Height = 1, RadialSegments = 8 }, model.pines);
        Flush(root, new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 10 }, model.logs);
        return count;
    }

    private void Box(float x, float y, float z, float w, float h, float d, string color) =>
        boxes.Add((new Transform3D(Basis.FromScale(new Vector3(w, h, d)), new Vector3(x, y, z)), new Color(color)));

    // The preview fixture contains one horizontal surface track. The consist is a static scale study.
    private void StraightPreview(Corridor c)
    {
        float length = c.X2 - c.X1, mid = c.X1 + length / 2;
        Box(mid, 0.08f, c.Y1, length, 0.2f, 5, "998f7d");
        for (int i = 0; i < length; i++)
            Box(c.X1 + i + 0.5f, 0.26f, c.Y1, 0.45f, 0.18f, 3.8f, "604633");
        foreach (int side in new[] { -1, 1 })
            Box(mid, 0.44f, c.Y1 + side, length, 0.2f, 0.2f, "aab4ba");

        for (int car = 0; car < 5; car++)
        {
            float x = mid + 21 - car * 13;
            Box(x, 1.48f, 0, 12.5f, 0.6f, 3.4f, "283843");
            foreach (int end in new[] { -1, 1 })
                Box(x + 4 * end, 0.93f, 0, 3, 0.78f, 3.1f, "192431");
            if (car == 0)
            {
                Box(x, 2.75f, 0, 12, 2, 3.6f, "d83928");
                Box(x, 2.52f, 0, 12.1f, 0.44f, 3.66f, "ffe2a0");
                Box(x + 2.5f, 4.45f, 0, 4.5f, 1.5f, 3.65f, "ffdb92");
                Box(x + 2.5f, 4.47f, 0, 4.55f, 1, 3.72f, "1b3946");
                Box(x + 2.5f, 5.32f, 0, 5, 0.32f, 4, "cb3322");
                for (int i = 0; i < 6; i++)
                    Box(x - 5 + i * 0.7f, 3.8f, 0, 0.38f, 0.18f, 2.4f, "3b4851");
                foreach (int side in new[] { -1, 1 })
                    Box(x + 6, 3.1f, side, 0.24f, 0.46f, 0.46f, "fff4b0");
                continue;
            }

            Box(x, 1.9f, 0, 12, 0.42f, 3.6f, "c17828");
            for (int row = 0; row < 3; row++)
            for (int j = 0; j < 4 - row; j++)
            {
                var axis = Basis.FromScale(new Vector3(0.42f, 10.8f, 0.42f)).Rotated(Vector3.Back, Mathf.Pi / 2);
                logs.Add((new Transform3D(axis, new Vector3(x, 2.52f + row * 0.74f, (j - 1.5f + row / 2f) * 0.86f)),
                    new Color(j % 2 == 0 ? "ab612b" : "d99245")));
            }
            foreach (int side in new[] { -1, 1 })
            foreach (int end in new[] { -1, 1 })
                Box(x + end * 3.6f, 3.15f, side * 1.72f, 0.33f, 2.6f, 0.22f, "34434b");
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
