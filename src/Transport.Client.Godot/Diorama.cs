using Godot;
using System.Collections.Generic;
using Transport.Presentation;
using Transport.World;
using Transport.Simulation;

// Meshes are disposable. No Godot objects or material data enter the world model.
internal sealed class Diorama
{
    private readonly List<(Transform3D Pose, Color Tint)> boxes = new(), pines = new(), logs = new();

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
        if (snapshot.Alignment is { } path) model.Track(path, bounds);
        foreach (var extra in snapshot.Built) model.Track(extra, bounds, false);
        Flush(root, new BoxMesh(), model.boxes);
        Flush(root, new CylinderMesh { TopRadius = 0, BottomRadius = 1, Height = 1, RadialSegments = 8 }, model.pines);
        return count;
    }

    private Transform3D frame = Transform3D.Identity;

    private static Transform3D Frame(RailPose p) =>
        new(new Basis(Vector3.Up, -(float)p.Angle), new Vector3((float)p.X, 0, (float)p.Y));

    private void Box(float x, float y, float z, float w, float h, float d, string color) =>
        boxes.Add((frame * new Transform3D(Basis.FromScale(new Vector3(w, h, d)), new Vector3(x, y, z)), new Color(color)));

    // Draw only the short preview fixture. Metre intervals are disposable client geometry.
    private void Track(RailPath path, Transport.World.Window bounds, bool terminals = true)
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
        if (!terminals) return;
        foreach (long end in new[] { 1000L, path.LengthMm - 1000 })
        {
            frame = Frame(path.PointAt(end));
            Box(0, 1, 0, 0.6f, 1.5f, 3, "343b43");
            Box(0, 1.8f, 0, 0.8f, 0.6f, 3.6f, "d83928");
            Box(0, 1.8f, 0, 0.9f, 0.62f, 1.2f, "fff4cd");
        }
        frame = Frame(path.PointAt(FreightShuttle.WestMm));
        Platform(0, "be452e");
        frame = Frame(path.PointAt(FreightShuttle.EastMm));
        Platform(0, "167777");
    }
    private void Platform(float x, string roof)
    {
        Box(x, 0.6f, -5.3f, 68, 1.2f, 4.8f, "b9ac92");
        Box(x, 1.23f, -3.2f, 68, 0.08f, 0.3f, "ffd561");
        for (int dx = -24; dx <= 24; dx += 6)
            Box(x + dx, 3.2f, -5.5f, 0.3f, 4, 0.3f, "353d4c");
        Box(x, 5.3f, -5.5f, 52, 0.48f, 5, roof);
        Box(x, 5.6f, -5.5f, 52, 0.25f, 2.8f, roof);
        // Raised signal cabin with windows on both sides of the platform.
        Box(x, 4.5f, -5.5f, 9, 6.6f, 4.3f, "f6d697");
        Box(x, 6.7f, -5.5f, 9.1f, 1.7f, 4.4f, "244754");
        for (int i = -4; i <= 4; i += 2)
            Box(x + i, 6.7f, -5.5f, 0.24f, 1.75f, 4.54f, "fff0c8");
        Box(x, 7.9f, -5.5f, 10.2f, 0.5f, 5.4f, roof);
        Box(x, 8.3f, -5.5f, 9.6f, 0.4f, 3.6f, roof);
        Box(x + 3, 8.8f, -5.5f, 1, 1.8f, 1, "914636");
        for (int i = 0; i < 3; i++)
        {
            float stack = x + 27 + i * 2.4f;
            Box(stack, 2.25f, -5.4f, 2.2f, 2.1f, 2.2f, "d99548");
            Box(stack, 2.25f, -5.4f, 0.3f, 2.15f, 2.25f, "704832");
        }
    }

    public static Node3D CreateTrain(RailScenario rules, bool opposing = false)
    {
        var root = new Node3D { Name = "Freight" };
        for (int car = 0; car < rules.Cars; car++)
        {
            var body = new Node3D();
            root.AddChild(body);
            var model = new Diorama();
            model.Vehicle(car, opposing);
            Flush(body, new BoxMesh(), model.boxes);
            Flush(body, new CylinderMesh { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 10 }, model.logs);
        }
        return root;
    }

    public static void PlaceTrain(Node3D root, FreightShuttle service, long centreMm, bool opposing = false)
    {
        for (int car = 0; car < service.Rules.Cars; car++)
        {
            int slot = opposing ? service.Rules.Cars - 1 - car : car;
            var pose = VehiclePlacement.At(service.Line, service.VehicleCentre(centreMm, slot));
            root.GetChild<Node3D>(car).Transform = Frame(opposing ? pose with { Angle = pose.Angle + System.Math.PI } : pose);
        }
    }

    private void Vehicle(int car, bool opposing)
    {
        const float x = 0;
        Box(x, 1.48f, 0, 12.5f, 0.6f, 3.4f, "283843");
        foreach (int end in new[] { -1, 1 })
            Box(x + 4 * end, 0.93f, 0, 3, 0.78f, 3.1f, "192431");
        if (car == 0)
        {
            Box(x, 2.75f, 0, 12, 2, 3.6f, opposing ? "1874bf" : "d83928");
            Box(x, 2.52f, 0, 12.1f, 0.44f, 3.66f, "ffe2a0");
            Box(x + 2.5f, 4.45f, 0, 4.5f, 1.5f, 3.65f, "ffdb92");
            Box(x + 2.5f, 4.47f, 0, 4.55f, 1, 3.72f, "1b3946");
            Box(x + 2.5f, 5.32f, 0, 5, 0.32f, 4, opposing ? "13578d" : "cb3322");
            for (int i = 0; i < 6; i++)
                Box(x - 5 + i * 0.7f, 3.8f, 0, 0.38f, 0.18f, 2.4f, "3b4851");
            foreach (int side in new[] { -1, 1 })
                Box(x + 6, 3.1f, side, 0.24f, 0.46f, 0.46f, "fff4b0");
            return;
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
