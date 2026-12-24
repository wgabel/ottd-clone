using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Transport.World;

// Draws depots and trains and finds the one under the mouse. Reads the game and holds only pictures.
internal partial class TrainModels : Node3D
{
    // Body and roof colors repeat after the last pair. The number above the engine identifies a train.
    private static readonly (string Body, string Roof)[] Liveries =
        [("d83928", "cb3322"), ("1874bf", "13578d"), ("e0a21b", "b87f0c"), ("7b4bb0", "5d3489"), ("1f8f7a", "146b5b")];
    // Parts are made for vehicles this long. Others are stretched.
    private const float ModelLength = 13;
    private static readonly Color Calm = new("fff4cd"), Waits = new("ffc24a"), Trouble = new("ff7a68"), Chosen = new("ffffff");

    private readonly MultiMeshInstance3D[] engines = [.. Liveries.Select(l => Instances(Engine(l.Body, l.Roof)))];
    private readonly MultiMeshInstance3D wagons = Instances(Wagon()), sheds = Instances(Shed());
    private readonly List<Label3D> trainNames = [], depotNames = [];
    private readonly List<(int Id, Vector3 Middle, Vector3 Along)> vehicles = [];
    private readonly List<(int Id, Vector3 Middle, Vector3 Along)> depots = [];
    private (RailMap? Map, int Count) placed;
    public int Vehicles => vehicles.Count;
    public int Sheds => depots.Count;

    public override void _Ready()
    {
        foreach (var item in engines) AddChild(item);
        AddChild(wagons);
        AddChild(sheds);
    }

    // Fraction is the part of the next tick that has passed. Trains are drawn on their way from the last tick but one
    // to the last, so nothing is ever drawn where the game has not been yet.
    public void Display(Railway railway, IReadOnlyList<TrainView> trains, double fraction, int? train, int? depot)
    {
        ShowDepots(railway, depot);
        vehicles.Clear();
        var poses = Liveries.Select(_ => new List<Transform3D>()).ToArray();
        var cars = new List<Transform3D>();
        int named = 0;
        long length = railway.Rules.VehicleLength * 1000L;
        float stretch = length / 1000f / ModelLength;
        // A rigid body spans its two bogies.
        long bogie = length * 4 / 13;
        foreach (var t in trains)
        {
            if (t.Depot != null) continue;
            long behind = (long)(t.SpeedUm * (1 - fraction) / 1000);
            Vector3? name = null;
            for (int car = 0; car < t.Wagons + 1; car++)
            {
                long middle = behind + car * length + length / 2;
                // A vehicle is out of sight as soon as either end of it is inside the depot.
                if (railway.PoseInTrain(t.Id, middle - bogie) is not { } front || railway.PoseInTrain(t.Id, middle + bogie) is not { } rear) continue;
                var at = new Vector3((float)((front.X + rear.X) / 2), 0, (float)((front.Y + rear.Y) / 2));
                double angle = Math.Atan2(front.Y - rear.Y, front.X - rear.X);
                var pose = new Transform3D(new Basis(Vector3.Up, -(float)angle) * Basis.FromScale(new(stretch, 1, 1)), at);
                (car == 0 ? poses[(t.Id - 1) % Liveries.Length] : cars).Add(pose);
                vehicles.Add((t.Id, at + Vector3.Up * 2, pose.Basis.X * ModelLength / 2));
                name ??= at;
            }
            if (name is not { } spot) continue;
            var color = t.Mode is TrainMode.Crashed or TrainMode.Lost ? Trouble : t.WaitingBlock != null ? Waits : Calm;
            Tag(trainNames, named++, t.Id.ToString(), spot + Vector3.Up * 11, color, t.Id == train);
        }
        for (int i = named; i < trainNames.Count; i++) trainNames[i].Hide();
        for (int i = 0; i < engines.Length; i++) Show(engines[i], poses[i]);
        Show(wagons, cars);
    }

    private void ShowDepots(Railway railway, int? chosen)
    {
        for (int i = 0; i < depots.Count && i < railway.Depots.Length; i++) Mark(depotNames[i], Calm, railway.Depots[i].Id == chosen);
        // A depot keeps its number for good, so the same map with the same last depot shows the same sheds.
        var now = (railway.Map, railway.Depots.Length == 0 ? 0 : railway.Depots[^1].Id * 100000 + railway.Depots.Length);
        if (ReferenceEquals(now.Map, placed.Map) && now.Item2 == placed.Count) return;
        placed = now;
        depots.Clear();
        var poses = new List<Transform3D>();
        double length = railway.Rules.VehicleLength + 2;
        foreach (var depot in railway.Depots)
        {
            // Stands over the last metres of track. On a curve it follows the chord.
            var path = railway.Tracks[depot.At.Track].Path;
            long inward = Math.Min((long)(length * 1000), path.LengthMm);
            var end = path.PointAt(depot.At.AtMm);
            var mouth = path.PointAt(depot.At.AtMm == 0 ? inward : path.LengthMm - inward);
            double angle = Math.Atan2(mouth.Y - end.Y, mouth.X - end.X);
            var middle = new Vector3((float)(end.X + Math.Cos(angle) * length / 2), 0, (float)(end.Y + Math.Sin(angle) * length / 2));
            var pose = new Transform3D(new Basis(Vector3.Up, -(float)angle) * Basis.FromScale(new((float)length / 15, 1, 1)), middle);
            Tag(depotNames, poses.Count, $"D{depot.Id}", middle + Vector3.Up * 14, Calm, depot.Id == chosen);
            poses.Add(pose);
            depots.Add((depot.Id, middle + Vector3.Up * 4, pose.Basis.X * 7.5f));
        }
        for (int i = poses.Count; i < depotNames.Count; i++) depotNames[i].Hide();
        Show(sheds, poses);
    }

    // The closest train or depot within reach of a point on the screen. A train wins over the shed around it.
    public (int? Train, int? Depot) Pick(Camera3D camera, Vector2 pixel)
    {
        const float reach = 14;
        var (train, trainAway) = Closest(vehicles);
        var (depot, depotAway) = Closest(depots);
        return trainAway <= reach && trainAway <= depotAway ? (train, null) : depotAway <= reach + 6 ? (null, depot) : (null, null);

        (int Id, float Distance) Closest(List<(int Id, Vector3 Middle, Vector3 Along)> items)
        {
            var best = (0, float.PositiveInfinity);
            foreach (var (id, middle, along) in items)
            {
                var near = Geometry2D.GetClosestPointToSegment(pixel, camera.UnprojectPosition(middle - along), camera.UnprojectPosition(middle + along));
                if (near.DistanceTo(pixel) is var distance && distance < best.Item2) best = (id, distance);
            }
            return best;
        }
    }

    // Labels keep one size on the screen, so numbers stay readable at any zoom.
    private void Tag(List<Label3D> labels, int index, string text, Vector3 at, Color color, bool chosen)
    {
        if (index == labels.Count)
        {
            labels.Add(new()
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = 0.0012f, FontSize = 40,
                OutlineSize = 14, NoDepthTest = true, OutlineModulate = new Color("142638")
            });
            AddChild(labels[index]);
        }
        var label = labels[index];
        label.Text = text;
        label.Position = at;
        label.Show();
        Mark(label, color, chosen);
    }

    private static void Mark(Label3D label, Color color, bool chosen)
    {
        label.Modulate = chosen && color == Calm ? Chosen : color;
        label.FontSize = chosen ? 56 : 40;
        label.OutlineSize = chosen ? 22 : 14;
    }

    private static MultiMeshInstance3D Instances(Mesh mesh) => new()
    {
        Multimesh = new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh }
    };

    private static void Show(MultiMeshInstance3D node, List<Transform3D> poses)
    {
        var mesh = node.Multimesh;
        if (mesh.InstanceCount < poses.Count) mesh.InstanceCount = Math.Max(16, poses.Count * 2);
        mesh.VisibleInstanceCount = poses.Count;
        node.Visible = poses.Count > 0;
        if (poses.Count == 0) return;
        // Three rows of a transform for each instance.
        var values = new float[mesh.InstanceCount * 12];
        for (int i = 0; i < poses.Count; i++)
        {
            var (b, o) = (poses[i].Basis, poses[i].Origin);
            new[] { b.Row0.X, b.Row0.Y, b.Row0.Z, o.X, b.Row1.X, b.Row1.Y, b.Row1.Z, o.Y, b.Row2.X, b.Row2.Y, b.Row2.Z, o.Z }.CopyTo(values, i * 12);
        }
        mesh.Buffer = values;
        // The unused rest would otherwise stretch the bounds to the middle of the map.
        var bounds = new Aabb(poses[0].Origin, Vector3.Zero);
        foreach (var pose in poses) bounds = bounds.Expand(pose.Origin);
        node.CustomAabb = bounds.Grow(16);
    }

    // Models -----------------------------------------------------------------------------------------------------------

    private static ArrayMesh Engine(string body, string roof)
    {
        var parts = Chassis();
        parts.AddRange([(0, 2.75f, 0, 12, 2, 3.6f, body), (0, 2.52f, 0, 12.1f, 0.44f, 3.66f, "ffe2a0"), (2.5f, 4.45f, 0, 4.5f, 1.5f, 3.65f, "ffdb92"),
            (2.5f, 4.47f, 0, 4.55f, 1, 3.72f, "1b3946"), (2.5f, 5.32f, 0, 5, 0.32f, 4, roof), (6, 3.1f, -1, 0.24f, 0.46f, 0.46f, "fff4b0"),
            (6, 3.1f, 1, 0.24f, 0.46f, 0.46f, "fff4b0")]);
        for (int i = 0; i < 6; i++) parts.Add((-5 + i * 0.7f, 3.8f, 0, 0.38f, 0.18f, 2.4f, "3b4851"));
        return Join(parts);
    }

    // An empty flat wagon, as there is no cargo yet.
    private static ArrayMesh Wagon()
    {
        var parts = Chassis();
        parts.Add((0, 1.9f, 0, 12, 0.42f, 3.6f, "b9a582"));
        foreach (int side in new[] { -1, 1 })
            foreach (int end in new[] { -1, 1 }) parts.Add((end * 3.6f, 3.15f, side * 1.72f, 0.33f, 2.6f, 0.22f, "34434b"));
        foreach (int end in new[] { -1, 1 }) parts.Add((end * 5.85f, 2.7f, 0, 0.3f, 1.5f, 3.6f, "7d6a4c"));
        return Join(parts);
    }

    private static List<(float X, float Y, float Z, float W, float H, float D, string Color)> Chassis() =>
        [(0, 1.48f, 0, 12.5f, 0.6f, 3.4f, "283843"), (-4, 0.93f, 0, 3, 0.78f, 3.1f, "192431"), (4, 0.93f, 0, 3, 0.78f, 3.1f, "192431")];

    // Fifteen metres long and open towards positive x, where trains come out.
    private static ArrayMesh Shed() => Join([
        (0, 3.6f, -3.6f, 15, 7.2f, 0.6f, "b8573f"), (0, 3.6f, 3.6f, 15, 7.2f, 0.6f, "b8573f"), (-7.2f, 3.6f, 0, 0.6f, 7.2f, 7, "a34b36"),
        (0, 0.35f, -3.6f, 15.1f, 0.7f, 0.8f, "8d8577"), (0, 0.35f, 3.6f, 15.1f, 0.7f, 0.8f, "8d8577"),
        (7.2f, 6.5f, 0, 0.7f, 1.6f, 7.8f, "f1dfb4"), (7.2f, 3.6f, -3.6f, 0.7f, 7.2f, 0.8f, "f1dfb4"), (7.2f, 3.6f, 3.6f, 0.7f, 7.2f, 0.8f, "f1dfb4"),
        (0, 7.5f, 0, 16, 0.7f, 8.8f, "3d5361"), (0, 8.2f, 0, 16, 0.7f, 6, "46606f"), (0, 8.9f, 0, 16, 0.7f, 3, "507082"),
        (-4, 4.4f, 3.65f, 2.2f, 2.4f, 0.7f, "244754"), (0, 4.4f, 3.65f, 2.2f, 2.4f, 0.7f, "244754"), (4, 4.4f, 3.65f, 2.2f, 2.4f, 0.7f, "244754"),
        (-4, 4.4f, -3.65f, 2.2f, 2.4f, 0.7f, "244754"), (0, 4.4f, -3.65f, 2.2f, 2.4f, 0.7f, "244754"), (4, 4.4f, -3.65f, 2.2f, 2.4f, 0.7f, "244754")]);

    // One mesh of colored boxes, so that every vehicle of a kind is drawn in a single batch.
    private static ArrayMesh Join(List<(float X, float Y, float Z, float W, float H, float D, string Color)> parts)
    {
        var box = new BoxMesh().GetMeshArrays();
        var (corners, normals, order) = (box[(int)Mesh.ArrayType.Vertex].AsVector3Array(), box[(int)Mesh.ArrayType.Normal].AsVector3Array(), box[(int)Mesh.ArrayType.Index].AsInt32Array());
        var (points, facing, colors, index) = (new List<Vector3>(), new List<Vector3>(), new List<Color>(), new List<int>());
        foreach (var p in parts)
        {
            index.AddRange(order.Select(i => i + points.Count));
            points.AddRange(corners.Select(c => new Vector3(p.X + c.X * p.W, p.Y + c.Y * p.H, p.Z + c.Z * p.D)));
            facing.AddRange(normals);
            colors.AddRange(Enumerable.Repeat(new Color(p.Color).SrgbToLinear(), corners.Length));
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = facing.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.8f });
        return mesh;
    }
}
