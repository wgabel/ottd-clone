using Godot;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;

// One post per exit of a passing place. The raised arm also communicates clearance without relying on color.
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

    public void Display(ImmutableArray<SignalView> signals)
    {
        while (posts.Count < signals.Length) Add();
        for (int i = 0; i < posts.Count; i++)
        {
            var (post, arm, lamp) = posts[i];
            post.Visible = i < signals.Length;
            if (!post.Visible) continue;
            var signal = signals[i];
            if (i >= shown.Length || shown[i].Pose != signal.Pose)
            {
                // Trains keep right, so the parallel track is always on the left.
                var p = signal.Pose.Offset(4);
                post.Position = new((float)p.X, 0, (float)p.Y);
                post.Rotation = new(0, -(float)p.Angle, 0);
            }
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
}
