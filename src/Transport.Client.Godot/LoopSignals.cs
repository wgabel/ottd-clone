using Godot;
using Transport.Simulation;
using Transport.World;

// Four exit posts. The raised arm also communicates clearance without relying on color.
internal partial class LoopSignals : Node3D
{
    private readonly Node3D[] arms = new Node3D[4];
    private readonly MeshInstance3D[] lamps = new MeshInstance3D[4];
    private readonly StandardMaterial3D stop = Light("ff3020"), go = Light("40ff91");
    private static StandardMaterial3D Light(string hex) => new()
    {
        AlbedoColor = new Color(hex), EmissionEnabled = true, Emission = new Color(hex),
        EmissionEnergyMultiplier = 1.8f
    };

    public void Setup()
    {
        var dark = new StandardMaterial3D { AlbedoColor = new Color("192936") };
        var pale = new StandardMaterial3D { AlbedoColor = new Color("fff3cf") };
        var cube = new BoxMesh();
        var lens = new SphereMesh { RadialSegments = 12, Rings = 6 };
        for (int i = 0; i < 4; i++)
        {
            var post = new Node3D();
            AddChild(post);
            void Box(Node3D root, Vector3 position, Vector3 size, Material material) =>
                root.AddChild(new MeshInstance3D { Mesh = cube, Position = position, Scale = size, MaterialOverride = material });
            Box(post, new(0, 0.6f, 0), new(1.6f, 1.2f, 1.6f), dark);
            Box(post, new(0, 3, 0), new(0.55f, 6, 0.55f), pale);
            Box(post, new(0, 5.7f, 0), new(1.7f, 2.4f, 1.7f), dark);
            lamps[i] = new MeshInstance3D { Mesh = lens, Position = new(0, 6, 0), Scale = Vector3.One * 2.25f };
            post.AddChild(lamps[i]);
            arms[i] = new Node3D { Position = new(0, 4.7f, 0) };
            post.AddChild(arms[i]);
            Box(arms[i], new(2.2f, 0, 0), new(3.2f, 0.8f, 0.75f), dark);
            Box(arms[i], new(3.2f, 0, 0), new(0.7f, 0.84f, 0.8f), pale);
        }
        Hide();
    }

    public void PositionPosts(RailPath loop, RailPath main, long signalOffsetMm)
    {
        var mid = main.PointAt(main.LengthMm / 2);
        var offset = mid.Offset(1);
        var other = loop.PointAt(loop.LengthMm / 2);
        int side = (offset.X - mid.X) * (other.X - mid.X) + (offset.Y - mid.Y) * (other.Y - mid.Y) > 0 ? 1 : -1;
        for (int i = 0; i < 4; i++)
        {
            var path = i < 2 ? loop : main;
            int direction = i % 2 == 0 ? -1 : 1;
            var p = path.PointAt(path.LengthMm / 2 + direction * signalOffsetMm)
                .Offset((i < 2 ? side : -side) * 4);
            var post = GetChild<Node3D>(i);
            post.Position = new((float)p.X, 0, (float)p.Y);
            post.Rotation = new(0, -(float)p.Angle + (direction < 0 ? Mathf.Pi : 0), 0);
        }
    }

    public void Display(TrainPose red, TrainPose blue)
    {
        for (int i = 0; i < 4; i++)
        {
            var exit = i % 2 == 0 ? Terminal.Start : Terminal.End;
            bool clear = (i < 2 ? red : blue).ClearedExit == exit;
            var target = clear ? go : stop;
            if (lamps[i].MaterialOverride == target) continue;
            lamps[i].MaterialOverride = target;
            arms[i].Rotation = new(0, 0, clear ? 0.85f : 0);
        }
    }
}
