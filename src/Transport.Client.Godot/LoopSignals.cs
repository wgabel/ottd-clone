using Godot;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;

// One post per loop exit. The raised arm also communicates clearance without relying on color.
internal partial class LoopSignals : Node3D
{
    private readonly List<(Node3D Post, Node3D Arm, MeshInstance3D Lamp)> posts = new();
    private readonly StandardMaterial3D stop = Light("ff3020"), go = Light("40ff91");
    private readonly StandardMaterial3D dark = new() { AlbedoColor = new Color("192936") }, pale = new() { AlbedoColor = new Color("fff3cf") };
    private readonly BoxMesh cube = new();
    private readonly SphereMesh lens = new() { RadialSegments = 12, Rings = 6 };
    private ImmutableArray<SignalView> shown = [];
    public int Showing => shown.Length;
    public int Clear => shown.Count(s => s.Clear);

    private static StandardMaterial3D Light(string hex) => new()
    {
        AlbedoColor = new Color(hex), EmissionEnabled = true, Emission = new Color(hex),
        EmissionEnergyMultiplier = 1.8f
    };

    // Signals come in pairs, one for each track of a loop.
    public void Display(ImmutableArray<SignalView> signals, long signalMm)
    {
        bool moved = signals.Length != shown.Length ||
            Enumerable.Range(0, signals.Length).Any(i => signals[i].AtMm != shown[i].AtMm || !ReferenceEquals(signals[i].Path, shown[i].Path));
        while (posts.Count < signals.Length) Add();
        for (int i = 0; i < posts.Count; i++)
        {
            var (post, arm, lamp) = posts[i];
            post.Visible = i < signals.Length;
            if (!post.Visible) continue;
            var signal = signals[i];
            if (moved) Place(post, signal, signals[i ^ 1], signalMm);
            var target = signal.Clear ? go : stop;
            if (lamp.MaterialOverride == target) continue;
            lamp.MaterialOverride = target;
            arm.Rotation = new(0, 0, signal.Clear ? 0.85f : 0);
        }
        shown = signals;
    }

    private void Add()
    {
        var post = new Node3D();
        AddChild(post);
        Box(post, new(0, 0.6f, 0), new(1.6f, 1.2f, 1.6f), dark);
        Box(post, new(0, 3, 0), new(0.55f, 6, 0.55f), pale);
        Box(post, new(0, 5.7f, 0), new(1.7f, 2.4f, 1.7f), dark);
        var lamp = new MeshInstance3D { Mesh = lens, Position = new(0, 6, 0), Scale = Vector3.One * 2.25f };
        post.AddChild(lamp);
        var arm = new Node3D { Position = new(0, 4.7f, 0) };
        post.AddChild(arm);
        Box(arm, new(2.2f, 0, 0), new(3.2f, 0.8f, 0.75f), dark);
        Box(arm, new(3.2f, 0, 0), new(0.7f, 0.84f, 0.8f), pale);
        posts.Add((post, arm, lamp));

        void Box(Node3D root, Vector3 position, Vector3 size, Material material) =>
            root.AddChild(new MeshInstance3D { Mesh = cube, Position = position, Scale = size, MaterialOverride = material });
    }

    // Stand outside the loop, away from the parallel track.
    private static void Place(Node3D post, SignalView signal, SignalView pair, long signalMm)
    {
        static int Direction(SignalView s) => s.Exit == Terminal.End ? 1 : -1;
        var mid = signal.Path.PointAt(signal.AtMm - Direction(signal) * signalMm);
        var other = pair.Path.PointAt(pair.AtMm - Direction(pair) * signalMm);
        var offset = mid.Offset(1);
        int side = (offset.X - mid.X) * (other.X - mid.X) + (offset.Y - mid.Y) * (other.Y - mid.Y) > 0 ? -1 : 1;
        var p = signal.Path.PointAt(signal.AtMm).Offset(side * 4);
        post.Position = new((float)p.X, 0, (float)p.Y);
        post.Rotation = new(0, -(float)p.Angle + (Direction(signal) < 0 ? Mathf.Pi : 0), 0);
    }
}
