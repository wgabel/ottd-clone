using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;
using Transport.World;

// Draws depots and trains and finds the one under the mouse. Reads the game and holds only pictures.
internal partial class TrainModels : Node3D
{
    // Body and roof colors repeat after the last pair. The number above the engine identifies a train.
    private static readonly (string Body, string Roof)[] Liveries =
        [("d8a940", "3a2b38"), ("5d7f90", "3a2b38"), ("a8583c", "3a2b38"), ("7d6f9c", "3a2b38"), ("7c8a55", "3a2b38")];
    // The better locomotives look the same on every train.
    private static readonly (string Body, string Roof)[] Better = [("8f86b0", "4a4466"), ("d9cfa8", "6b5a2c")];
    private static readonly int Engines = Liveries.Length + Better.Length;
    private static int LookOf(TrainView t) => t.Engine is { } kind and not EngineKind.Coal ? Liveries.Length + (int)kind - 1 : (t.Id - 1) % Liveries.Length;
    // Parts are made for vehicles this long. Others are stretched.
    private const float ModelLength = 13;
    private static readonly Color Calm = new("fff4cd"), Waits = new("ffc24a"), Trouble = new("ff7a68"), Chosen = new("ffffff");

    // Fine strokes are only worth drawing in views up to this height.
    private const float Close = 130;
    private readonly (ArrayMesh Near, ArrayMesh Far)[] meshes = [.. Liveries.Concat(Better).Select(l => Models.Engine(l.Body, l.Roof)), .. Enum.GetValues<WagonKind>().Select(Models.Wagon), default];
    private readonly MultiMeshInstance3D[] engines;
    // One kind of picture for each kind of wagon.
    private readonly MultiMeshInstance3D[] wagons;
    private readonly MultiMeshInstance3D sheds;
    // Heaps on loaded wagons, one kind for each resource.
    private readonly MultiMeshInstance3D[] loads = [.. Enum.GetValues<Resource>().Select(r => Instances(Models.Load(r)))];
    public int Loaded => loads.Sum(l => l.Visible ? l.Multimesh.VisibleInstanceCount : 0);
    private bool far;
    private readonly List<Label3D> trainNames = [], depotNames = [];
    private readonly List<(int Id, Vector3 Middle, Vector3 Along)> vehicles = [];
    private readonly List<(int Id, Vector3 Middle, Vector3 Along)> depots = [];
    private (RailMap? Map, int Count) placed;
    public int Vehicles => vehicles.Count;
    public float Highest => vehicles.Max(v => v.Middle.Y);
    public float Steepest => vehicles.Max(v => MathF.Abs(v.Along.Normalized().Y));
    public int Sheds => depots.Count;

    public TrainModels(Palette palette)
    {
        meshes[^1] = Models.Shed(palette);
        engines = [.. meshes[..Engines].Select(m => Instances(m.Near))];
        wagons = [.. meshes[Engines..^1].Select(m => Instances(m.Near))];
        sheds = Instances(meshes[^1].Near);
    }

    // Depots belong to the map. Trains keep their colors everywhere.
    public void Wear(Palette palette)
    {
        meshes[^1] = Models.Shed(palette);
        sheds.Multimesh.Mesh = far ? meshes[^1].Far : meshes[^1].Near;
    }

    public void Zoom(float metres)
    {
        if (far == metres > Close) return;
        far = !far;
        foreach (var (node, mesh) in engines.Concat(wagons).Append(sheds).Zip(meshes)) node.Multimesh.Mesh = far ? mesh.Far : mesh.Near;
    }

    public override void _Ready()
    {
        foreach (var item in engines) AddChild(item);
        foreach (var item in wagons) AddChild(item);
        foreach (var item in loads) AddChild(item);
        AddChild(sheds);
    }

    // Fraction is the part of the next tick that has passed. Trains are drawn on their way from the last tick but one
    // to the last, so nothing is ever drawn where the game has not been yet.
    public void Display(Railway railway, IReadOnlyList<TrainView> trains, double fraction, int? train, int? depot)
    {
        ShowDepots(railway, depot);
        vehicles.Clear();
        var poses = engines.Select(_ => new List<Transform3D>()).ToArray();
        var cars = wagons.Select(_ => new List<Transform3D>()).ToArray();
        var heaps = loads.Select(_ => new List<Transform3D>()).ToArray();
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
            var order = t.Contents;
            for (int car = 0; car < t.Wagons + 1; car++)
            {
                long middle = behind + car * length + length / 2;
                // A vehicle is out of sight as soon as either end of it is inside the depot.
                if (railway.PlaceInTrain(t.Id, middle - bogie) is not var (front, high) || railway.PlaceInTrain(t.Id, middle + bogie) is not var (rear, low)) continue;
                // Nothing is drawn while it is half way through a portal.
                if (double.Hypot(front.X - rear.X, front.Y - rear.Y) * 1000 > 3 * bogie) continue;
                var at = new Vector3((float)((front.X + rear.X) / 2), (high + low) / 2000f, (float)((front.Y + rear.Y) / 2));
                double angle = Math.Atan2(front.Y - rear.Y, front.X - rear.X);
                float climb = MathF.Atan2((high - low) / 1000f, (float)double.Hypot(front.X - rear.X, front.Y - rear.Y));
                var pose = new Transform3D(new Basis(Vector3.Up, -(float)angle) * new Basis(Vector3.Back, climb) * Basis.FromScale(new(stretch, 1, 1)), at);
                (car == 0 ? poses[LookOf(t)] : cars[(int)order[car - 1].Kind]).Add(pose);
                if (car > 0) foreach (var (r, heap) in Heaps(order[car - 1], pose)) heaps[(int)r].Add(heap);
                vehicles.Add((t.Id, at + Vector3.Up * 2, pose.Basis.X * ModelLength / 2));
                name ??= at;
            }
            if (name is not { } spot) continue;
            var color = t.Mode is TrainMode.Crashed or TrainMode.Lost ? Trouble : t.WaitingBlock != null || t.WaitingRift != null ? Waits : Calm;
            Tag(trainNames, named++, t.Id.ToString(), spot + Vector3.Up * 11, color, t.Id == train);
        }
        for (int i = named; i < trainNames.Count; i++) trainNames[i].Hide();
        for (int i = 0; i < engines.Length; i++) Show(engines[i], poses[i]);
        for (int i = 0; i < wagons.Length; i++) Show(wagons[i], cars[i]);
        for (int i = 0; i < loads.Length; i++) Show(loads[i], heaps[i]);
    }

    // The same models for a picture of a train in a window.
    public Mesh EngineOf(TrainView train) => meshes[LookOf(train)].Near;
    public Mesh WagonOf(WagonKind kind) => meshes[Engines + (int)kind].Near;
    public Mesh LoadOf(Resource resource) => loads[(int)resource].Multimesh.Mesh;

    // The goods that show on a wagon. Several kinds share its length by weight. Nobody sees into a covered or a tank wagon.
    public static IEnumerable<(Resource Resource, Transform3D Pose)> Heaps(WagonView wagon, Transform3D pose)
    {
        if (wagon.Kind is WagonKind.Covered or WagonKind.Tank) yield break;
        const float bed = 11.6f;
        float all = wagon.Tonnes, front = bed / 2;
        foreach (var (resource, tonnes) in wagon.Goods)
        {
            float share = tonnes / all;
            yield return (resource, pose * new Transform3D(Basis.FromScale(new(share, 1, 1)), new(front - share * bed / 2, 0, 0)));
            front -= share * bed;
        }
    }

    // Depots stand out while the player chooses one, and fade while the player chooses a yard.
    public bool Picking { get; set; }
    public bool Faded { get; set; }

    private void ShowDepots(Railway railway, int? chosen)
    {
        for (int i = 0; i < depots.Count && i < railway.Depots.Length; i++)
        {
            Mark(depotNames[i], Picking ? Ui.Lit : Faded ? new(Calm, 0.3f) : Calm, Picking || railway.Depots[i].Id == chosen);
            depotNames[i].OutlineModulate = new(Ui.Dark, Faded ? 0.3f : 1);
        }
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
            // Stands level at the height of the track in its middle.
            var track = railway.Tracks[depot.At.Track];
            float height = track.HeightMm(depot.At.AtMm == 0 ? inward / 2 : path.LengthMm - inward / 2) / 1000f;
            var middle = new Vector3((float)(end.X + Math.Cos(angle) * length / 2), height, (float)(end.Y + Math.Sin(angle) * length / 2));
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

        (int Id, float Distance) Closest(List<(int, Vector3, Vector3)> items) => TrainModels.Closest(items, camera, pixel);
    }

    // The depot below a dropped card, whatever else is there.
    public int? PickDepot(Camera3D camera, Vector2 pixel) => Closest(depots, camera, pixel) is (var id, < 34) ? id : null;

    private static (int Id, float Distance) Closest(List<(int Id, Vector3 Middle, Vector3 Along)> items, Camera3D camera, Vector2 pixel)
    {
        var best = (0, float.PositiveInfinity);
        foreach (var (id, middle, along) in items)
        {
            if (camera.IsPositionBehind(middle - along) || camera.IsPositionBehind(middle + along)) continue;
            var near = Geometry2D.GetClosestPointToSegment(pixel, camera.UnprojectPosition(middle - along), camera.UnprojectPosition(middle + along));
            if (near.DistanceTo(pixel) is var distance && distance < best.Item2) best = (id, distance);
        }
        return best;
    }

    // Godot draws labels of a fixed size larger with a narrow perspective.
    internal static bool Flat { get; set; } = true;
    internal static float Fine(float size) => Flat ? size : size * MathF.Tan(MathF.PI / 12);

    // Labels keep one size on the screen, so numbers stay readable at any zoom.
    private void Tag(List<Label3D> labels, int index, string text, Vector3 at, Color color, bool chosen)
    {
        if (index == labels.Count)
        {
            labels.Add(new()
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = Fine(0.0012f), FontSize = 40,
                OutlineSize = 14, NoDepthTest = true, OutlineModulate = Ui.Dark, Font = Ui.Narrow, Uppercase = true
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

    internal static MultiMeshInstance3D Instances(Mesh mesh) => new()
    {
        Multimesh = new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh }
    };

    internal static void Show(MultiMeshInstance3D node, List<Transform3D> poses)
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
}
