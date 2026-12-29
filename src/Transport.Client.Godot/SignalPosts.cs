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
    private const string Go = "25e06a", Stop = "ff3426";
    private readonly StandardMaterial3D go = Light(Go), stop = Light(Stop);
    private readonly ArrayMesh pole = Models.SignalPost(), pointer = Models.SignalBoard(), plate = Models.PathBoard(false), plates = Models.PathBoard(true);
    private readonly SphereMesh lens = new() { RadialSegments = 12, Rings = 6 };
    private readonly List<(Node3D Post, Node3D Ahead, Node3D Behind, MeshInstance3D AheadLens, MeshInstance3D BehindLens, MeshInstance3D[] Boards)> posts = new();
    private RailMap? shown;
    public int Showing => posts.Count(p => p.Post.Visible);

    public int Red => posts.Where(p => p.Post.Visible).Sum(p => Shows(p.Ahead, p.AheadLens) + Shows(p.Behind, p.BehindLens));
    private int Shows(Node3D board, MeshInstance3D lens) => board.Visible && lens.MaterialOverride == stop ? 1 : 0;

    // Lamps are the only pure red and green in the picture. They are drawn after the shade and ignore light and grain.
    private static StandardMaterial3D Light(string color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(color), RenderPriority = 2,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Always,
        NextPass = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(Sketch.Black), RenderPriority = 1,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Front, Grow = true, GrowAmount = 0.12f
        }
    };

    // Brighter than white, lamps start to glow.
    public void Shine(float strength)
    {
        foreach (var (lamp, color) in new[] { (go, Go), (stop, Stop) })
            lamp.AlbedoColor = (new Color(color).SrgbToLinear() * strength).LinearToSrgb() with { A = 1 };
    }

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
            var (post, ahead, behind, _, _, boards) = posts[i];
            post.Visible = i < railway.Signals.Length;
            if (!post.Visible) continue;
            var signal = railway.Signals[i];
            var pose = railway.PoseAt(signal.At);
            // On the right of the track, unless only the left is clear of other track.
            double side = signal.Way == SignalWay.Backward ? -Aside : Aside;
            if (Blocked(side) && !Blocked(-side)) side = -side;
            var p = pose.Offset(side);
            post.Position = new((float)p.X, railway.HeightMm(signal.At) / 1000f, (float)p.Y);
            post.Rotation = new(0, -(float)p.Angle, 0);
            ahead.Visible = signal.Way != SignalWay.Backward;
            behind.Visible = signal.Way != SignalWay.Forward;
            foreach (var board in boards) board.Mesh = signal.Kind switch { SignalKind.Path => plate, SignalKind.OneWayPath => plates, _ => pointer };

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
        post.AddChild(new MeshInstance3D { Mesh = pole });
        var ((ahead, aheadLens, front), (behind, behindLens, back)) = (Board(1), Board(-1));
        posts.Add((post, ahead, behind, aheadLens, behindLens, [front, back]));

        // Each lamp hangs on the side of the block it describes.
        (Node3D, MeshInstance3D, MeshInstance3D) Board(int direction)
        {
            var board = new Node3D();
            post.AddChild(board);
            var sign = new MeshInstance3D { Mesh = pointer, Rotation = new(0, direction > 0 ? 0 : Mathf.Pi, 0) };
            board.AddChild(sign);
            var lamp = new MeshInstance3D { Mesh = lens, Position = new(1.35f * direction, 7.4f, 0), Scale = Vector3.One * 2.25f, MaterialOverride = go };
            lamp.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            board.AddChild(lamp);
            return (board, lamp, sign);
        }
    }
}
