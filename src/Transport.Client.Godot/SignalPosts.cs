using Godot;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Transport.World;

// One post per signal. Its boards and lamps point the way trains may pass, so a two-way signal has a board on both sides.
internal partial class SignalPosts : Node3D
{
    // Lateral distance from the middle of the track.
    private const double Aside = 4;
    private readonly StandardMaterial3D go = Light("0fae4a", "12d65a"), stop = Light("c4211b", "ff3226");
    private readonly StandardMaterial3D dark = new() { AlbedoColor = new Color("192936") }, pale = new() { AlbedoColor = new Color("fff3cf") };
    private readonly BoxMesh cube = new();
    private readonly PrismMesh arrow = new();
    private readonly SphereMesh lens = new() { RadialSegments = 12, Rings = 6 };
    private readonly List<(Node3D Post, Node3D Ahead, Node3D Behind, MeshInstance3D AheadLens, MeshInstance3D BehindLens)> posts = new();
    private RailMap? shown;
    public int Showing => posts.Count(p => p.Post.Visible);

    public int Red => posts.Where(p => p.Post.Visible).Sum(p => Shows(p.Ahead, p.AheadLens) + Shows(p.Behind, p.BehindLens));
    private int Shows(Node3D board, MeshInstance3D lens) => board.Visible && lens.MaterialOverride == stop ? 1 : 0;

    private static StandardMaterial3D Light(string albedo, string glow) => new()
    {
        AlbedoColor = new Color(albedo), EmissionEnabled = true, Emission = new Color(glow), EmissionEnergyMultiplier = 0.6f
    };

    public void Display(Railway railway)
    {
        Place(railway);
        for (int i = 0; i < railway.Signals.Length; i++)
        {
            posts[i].AheadLens.MaterialOverride = railway.IsGreen(railway.Signals[i], true) ? go : stop;
            posts[i].BehindLens.MaterialOverride = railway.IsGreen(railway.Signals[i], false) ? go : stop;
        }
    }

    // The map is replaced on every edit, so an unchanged one needs no work.
    private void Place(Railway railway)
    {
        if (ReferenceEquals(shown, railway.Map)) return;
        shown = railway.Map;
        while (posts.Count < railway.Signals.Length) Add();
        for (int i = 0; i < posts.Count; i++)
        {
            var (post, ahead, behind, _, _) = posts[i];
            post.Visible = i < railway.Signals.Length;
            if (!post.Visible) continue;
            var signal = railway.Signals[i];
            var pose = railway.PoseAt(signal.At);
            // On the right of the track, unless only the left is clear of other track.
            double side = signal.Way == SignalWay.Backward ? -Aside : Aside;
            if (Blocked(side) && !Blocked(-side)) side = -side;
            var p = pose.Offset(side);
            post.Position = new((float)p.X, 0, (float)p.Y);
            post.Rotation = new(0, -(float)p.Angle, 0);
            ahead.Visible = signal.Way != SignalWay.Backward;
            behind.Visible = signal.Way != SignalWay.Forward;

            bool Blocked(double lateral)
            {
                var spot = pose.Offset(lateral);
                return railway.Tracks.Any(t => t.Path.Within(spot.X, spot.Y, Aside - 0.5));
            }
        }
    }

    private void Add()
    {
        var post = new Node3D();
        AddChild(post);
        Part(post, cube, new(0, 0.6f, 0), new(1.6f, 1.2f, 1.6f), dark);
        Part(post, cube, new(0, 3, 0), new(0.55f, 6, 0.55f), pale);
        Part(post, cube, new(0, 6.4f, 0), new(1.7f, 1.7f, 1.7f), dark);
        var ((ahead, aheadLens), (behind, behindLens)) = (Board(1), Board(-1));
        posts.Add((post, ahead, behind, aheadLens, behindLens));

        // The prism points up. Turned on its side it points along the track. Each lamp hangs on the side of the block it
        // describes.
        (Node3D, MeshInstance3D) Board(int direction)
        {
            var board = new Node3D();
            post.AddChild(board);
            Part(board, cube, new(1.4f * direction, 4.2f, 0), new(2, 0.8f, 0.8f), pale);
            Part(board, arrow, new(3.3f * direction, 4.2f, 0), new(2.6f, 1.8f, 0.8f), pale).Rotation = new(0, 0, -Mathf.Pi / 2 * direction);
            return (board, Part(board, lens, new(1.35f * direction, 7.4f, 0), Vector3.One * 2.25f, go));
        }

        static MeshInstance3D Part(Node3D root, Mesh mesh, Vector3 position, Vector3 size, Material material)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = position, Scale = size, MaterialOverride = material };
            root.AddChild(part);
            return part;
        }
    }
}
